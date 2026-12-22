// <copyright file="TextToSpeechService.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CanAtis.Atis;
using CanAtis.Config;
using CanAtis.Profiles.Models;
using CanAtis.Voice.WavPack;
using Serilog;

namespace CanAtis.TextToSpeech;

/// <summary>
/// Synthesizes speech with either the CAN TTS service (can-tts, DECtalk "Huge Harry") or the local Windows SAPI
/// engine, returning raw 48 kHz mono signed 16-bit little-endian PCM.
/// </summary>
public class TextToSpeechService : ITextToSpeechService
{
    /// <summary>The default synthesis endpoint.</summary>
    public const string DefaultSynthesisUrl = "https://tts.ceruleanavi.net/speech/synthesize";

    /// <summary>The default voice catalogue endpoint.</summary>
    public const string DefaultVoicesUrl = "https://tts.ceruleanavi.net/speech/voices";

    /// <summary>Voice identifier prefix for local Windows SAPI voices.</summary>
    public const string WindowsVoiceIdPrefix = "windows:";

    /// <summary>Display name prefix for local Windows SAPI voices.</summary>
    public const string WindowsVoiceNamePrefix = "Windows: ";

    /// <summary>Voice identifier for the system default Windows SAPI voice.</summary>
    public const string WindowsDefaultVoiceId = "windows:default";

    /// <summary>Display name for the system default Windows SAPI voice.</summary>
    public const string WindowsDefaultVoiceName = "Windows: Default";

    /// <summary>SAPI <c>SpeechAudioFormatType.SAFT48kHz16BitMono</c> format identifier.</summary>
    public const int Saft48kHz16BitMono = 38;

    private const string DefaultVoiceId = "huge-harry";
    private const int MinSpeechRate = 120;
    private const int MaxSpeechRate = 240;
    private const int MaxTextLength = 10_000;
    private const int MaxPcmBytes = 32 * 1024 * 1024;
    private const int MaxBusyRetries = 2;
    private static readonly TimeSpan s_defaultRetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_maxRetryDelay = TimeSpan.FromSeconds(10);

    private static readonly VoiceMetaData s_fallbackVoice = new() { Name = "Huge Harry", Id = DefaultVoiceId };

    private readonly IAppConfig _appConfig;
    private readonly HttpClient _httpClient;
    private readonly string _synthesisUrl;
    private readonly string _voicesUrl;

    /// <summary>
    /// Initializes a new instance of the <see cref="TextToSpeechService"/> class.
    /// </summary>
    /// <param name="appConfig">The application configuration holding the CAN ID and network password.</param>
    public TextToSpeechService(IAppConfig appConfig)
    {
        _appConfig = appConfig;
        _synthesisUrl = ReadUrl("CAN_TTS_URL", DefaultSynthesisUrl);
        _voicesUrl = ReadUrl("CAN_TTS_VOICES_URL", DefaultVoicesUrl);

        // Synthesis can take up to 30 seconds server-side; allow a margin beyond that.
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        var version = typeof(TextToSpeechService).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "CanAtis/" + version);
    }

    /// <inheritdoc />
    public List<VoiceMetaData> VoiceList { get; private set; } = [s_fallbackVoice];

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> BuiltInContractions { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task Initialize()
    {
        List<VoiceMetaData> voices;
        try
        {
            using var response = await _httpClient.GetAsync(_voicesUrl);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            var remote = JsonSerializer.Deserialize(json, SourceGenerationContext.NewDefault.ListVoiceMetaData);
            var valid = remote?.Where(v => !string.IsNullOrWhiteSpace(v.Name) && !string.IsNullOrWhiteSpace(v.Id))
                .ToList();
            voices = valid is { Count: > 0 } ? valid : [s_fallbackVoice];
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not load the CAN TTS voice list from {Url}; using Huge Harry", _voicesUrl);
            voices = [s_fallbackVoice];
        }

        if (OperatingSystem.IsWindows())
            voices.AddRange(await LoadWindowsVoices());

        VoiceList = voices;
    }

    /// <inheritdoc />
    public async Task<byte[]?> RequestAudio(string text, AtisStation station, char atisLetter,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var voiceName = station.AtisVoice.Voice;
        if (station.AtisVoice.AlternatingVoices is { Length: >= 2 } voices)
        {
            var index = (atisLetter - station.CodeRange.Low) % voices.Length;
            voiceName = voices[index < 0 ? index + voices.Length : index];
        }

        if (TryResolveWindowsVoice(voiceName, out var windowsVoice))
            return await RequestWindowsAudio(text, windowsVoice, station.AtisVoice.SpeechRate, cancellationToken);

        return await RequestCanTtsAudio(text, voiceName, station.AtisVoice.SpeechRate, cancellationToken);
    }

    /// <summary>
    /// Determines whether a voice display name or identifier uses a local Windows SAPI prefix.
    /// </summary>
    /// <param name="voiceName">The configured voice name or identifier.</param>
    /// <returns><c>true</c> if prefixed as a Windows SAPI voice; otherwise <c>false</c>.</returns>
    public static bool IsWindowsVoiceName(string? voiceName) =>
        !string.IsNullOrWhiteSpace(voiceName) &&
        (voiceName.StartsWith(WindowsVoiceNamePrefix, StringComparison.OrdinalIgnoreCase) ||
         voiceName.StartsWith(WindowsVoiceIdPrefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Determines whether the configured voice targets the local Windows SAPI engine.
    /// </summary>
    /// <param name="voiceName">The voice name or identifier from station settings.</param>
    /// <param name="windowsVoice">The resolved Windows voice token ID or description, or <c>null</c> for the system default.</param>
    /// <returns><c>true</c> if the voice should be synthesized with Windows SAPI; otherwise <c>false</c>.</returns>
    public bool TryResolveWindowsVoice(string? voiceName, out string? windowsVoice)
    {
        windowsVoice = null;
        if (string.IsNullOrWhiteSpace(voiceName) ||
            string.Equals(voiceName, "Default", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var match = VoiceList.FirstOrDefault(v =>
            string.Equals(v.Name, voiceName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(v.Id, voiceName, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            if (!IsWindowsVoice(match))
                return false;

            windowsVoice = ExtractWindowsSelector(match.Id);
            return true;
        }

        if (voiceName.StartsWith(WindowsVoiceIdPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var selector = voiceName[WindowsVoiceIdPrefix.Length..].Trim();
            windowsVoice = selector.Length == 0 || string.Equals(selector, "Default", StringComparison.OrdinalIgnoreCase)
                ? null
                : selector;
            return true;
        }

        var legacy = VoiceList.FirstOrDefault(v =>
            IsWindowsVoice(v) &&
            (string.Equals(v.Name, WindowsVoiceNamePrefix + voiceName, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(v.Id, WindowsVoiceIdPrefix + voiceName, StringComparison.OrdinalIgnoreCase)));
        if (legacy != null)
        {
            windowsVoice = ExtractWindowsSelector(legacy.Id);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Makes ATIS text acceptable to the service: ASCII only, no square brackets (which DECtalk would
    /// interpret as inline commands), at most 10,000 characters.
    /// </summary>
    /// <param name="text">The text to prepare.</param>
    /// <returns>The prepared text.</returns>
    public static string PrepareText(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormKD))
        {
            if (c is '[' or ']')
            {
                builder.Append(' ');
            }
            else if (c is '\r' or '\n' or '\t' || (c >= ' ' && c <= '~'))
            {
                builder.Append(c);
            }
            else if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                // Drop combining accents left over from normalization (e.g. "é" -> "e").
            }
            else if (char.IsWhiteSpace(c))
            {
                builder.Append(' ');
            }
            else
            {
                throw new AtisBuilderException(
                    "The CAN TTS service only supports English text. Remove non-English characters " +
                    $"(such as '{c}') from the voice ATIS, select a local Windows voice, or use a WAV voice pack.");
            }
        }

        var result = builder.ToString().Trim();
        if (result.Length == 0)
            throw new AtisBuilderException("The voice ATIS has no speakable English text.");

        if (result.Length > MaxTextLength)
            throw new AtisBuilderException($"The voice ATIS is longer than {MaxTextLength} characters.");

        return result;
    }

    private async Task<byte[]?> RequestCanTtsAudio(string text, string? voiceName, int speechRate,
        CancellationToken cancellationToken)
    {
        var spoken = PrepareText(text);

        var cid = _appConfig.UserId?.Trim();
        var password = _appConfig.PasswordDecrypted;
        if (string.IsNullOrEmpty(cid) || string.IsNullOrEmpty(password))
            throw new AtisBuilderException("Text to speech requires your CAN ID and network password in user settings.");

        var request = new TextToSpeechRequestDto
        {
            Text = spoken,
            Voice = ResolveCanVoiceId(voiceName),
            SpeechRate = Math.Clamp(speechRate, MinSpeechRate, MaxSpeechRate),
            Cid = cid,
            Password = password,
        };
        var json = JsonSerializer.Serialize(request, SourceGenerationContext.NewDefault.TextToSpeechRequestDto);

        for (var attempt = 0; ; attempt++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, _synthesisUrl)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };

            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(message, cancellationToken);
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new AtisBuilderException("The CAN TTS service timed out.");
            }
            catch (HttpRequestException ex)
            {
                Log.Error(ex, "Could not reach the CAN TTS service at {Url}", _synthesisUrl);
                throw new AtisBuilderException($"Could not reach the CAN TTS service: {ex.Message}");
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                    return await ReadPcm(response, cancellationToken);

                var error = await ReadError(response, cancellationToken);
                if (response.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < MaxBusyRetries)
                {
                    // Never trust the server's Retry-After blindly; keep the wait short and bounded.
                    var delay = response.Headers.RetryAfter?.Delta ?? s_defaultRetryDelay;
                    if (delay < TimeSpan.Zero || delay > s_maxRetryDelay)
                        delay = delay < TimeSpan.Zero ? s_defaultRetryDelay : s_maxRetryDelay;

                    await Task.Delay(delay + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 500)), cancellationToken);
                    continue;
                }

                Log.Error("CAN TTS request failed: HTTP {Status} {Error}", (int)response.StatusCode, error);
                throw new AtisBuilderException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized =>
                        "The CAN TTS service rejected your CAN ID or network password. Check your user settings.",
                    HttpStatusCode.BadRequest => $"The CAN TTS service rejected the request: {error}",
                    HttpStatusCode.ServiceUnavailable => "The CAN TTS service is busy or not ready. Try again shortly.",
                    HttpStatusCode.GatewayTimeout => "The CAN TTS service timed out. Try a shorter ATIS.",
                    _ => $"The CAN TTS service failed (HTTP {(int)response.StatusCode}): {error}",
                });
            }
        }
    }

    private string ResolveCanVoiceId(string? voiceName)
    {
        var canVoices = VoiceList.Where(v => !IsWindowsVoice(v)).ToList();
        if (!string.IsNullOrWhiteSpace(voiceName))
        {
            var match = canVoices.FirstOrDefault(v =>
                string.Equals(v.Name, voiceName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(v.Id, voiceName, StringComparison.OrdinalIgnoreCase));
            if (match != null)
                return match.Id;

            if (!string.Equals(voiceName, "Default", StringComparison.OrdinalIgnoreCase))
                Log.Warning("Voice {Voice} is not provided by the CAN TTS service; using {Fallback}", voiceName,
                    canVoices.Count > 0 ? canVoices[0].Name : s_fallbackVoice.Name);
        }

        return canVoices.Count > 0 ? canVoices[0].Id : DefaultVoiceId;
    }

    private static bool IsWindowsVoice(VoiceMetaData voice) =>
        voice.Id.StartsWith(WindowsVoiceIdPrefix, StringComparison.OrdinalIgnoreCase);

    private static string? ExtractWindowsSelector(string voiceId) =>
        string.Equals(voiceId, WindowsDefaultVoiceId, StringComparison.OrdinalIgnoreCase)
            ? null
            : voiceId[WindowsVoiceIdPrefix.Length..];

    private static async Task<byte[]?> RequestWindowsAudio(string text, string? voiceSelector, int speechRate,
        CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
            throw new AtisBuilderException("Windows local text-to-speech is only available on Windows.");

        try
        {
            return await RunSta(() => SynthesizeWindows(text, voiceSelector, speechRate, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (AtisBuilderException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error synthesizing Windows speech with voice {Voice}", voiceSelector ?? "Default");
            throw new AtisBuilderException($"Windows text-to-speech failed: {ex.Message}");
        }
    }

    [SupportedOSPlatform("windows")]
    private static async Task<List<VoiceMetaData>> LoadWindowsVoices()
    {
        try
        {
            return await RunSta(() =>
            {
                dynamic voice = CreateComObject("SAPI.SpVoice");
                try
                {
                    dynamic tokens = voice.GetVoices();
                    try
                    {
                        List<VoiceMetaData> voices =
                        [
                            new() { Name = WindowsDefaultVoiceName, Id = WindowsDefaultVoiceId },
                        ];
                        for (var i = 0; i < (int)tokens.Count; i++)
                        {
                            dynamic token = tokens.Item(i);
                            try
                            {
                                var description = (string?)token.GetDescription();
                                var tokenId = (string?)token.Id;
                                if (!string.IsNullOrWhiteSpace(description) && !string.IsNullOrWhiteSpace(tokenId))
                                {
                                    voices.Add(new VoiceMetaData
                                    {
                                        Name = WindowsVoiceNamePrefix + description,
                                        Id = WindowsVoiceIdPrefix + tokenId,
                                    });
                                }
                            }
                            finally
                            {
                                ReleaseComObject(token);
                            }
                        }

                        return voices;
                    }
                    finally
                    {
                        ReleaseComObject(tokens);
                    }
                }
                finally
                {
                    ReleaseComObject(voice);
                }
            });
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error enumerating Windows speech voices");
            return [];
        }
    }

    [SupportedOSPlatform("windows")]
    private static byte[] SynthesizeWindows(string text, string? voiceSelector, int rate,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        dynamic voice = CreateComObject("SAPI.SpVoice");
        try
        {
            SelectWindowsVoice(voice, voiceSelector);
            // The existing UI uses 180 as its baseline; SAPI uses -10 through +10.
            voice.Rate = Math.Clamp((rate - 180) / 10, -10, 10);
            var outputPath = Path.Combine(Path.GetTempPath(), $"can-atis-tts-{Guid.NewGuid():N}.wav");
            dynamic stream = CreateComObject("SAPI.SpFileStream");
            var streamOpen = false;
            try
            {
                stream.Format.Type = Saft48kHz16BitMono;
                stream.Open(outputPath, 3, false); // SSFMCreateForWrite
                streamOpen = true;

                voice.AudioOutputStream = stream;
                voice.Speak(text, 17); // SVSFlagsAsync | SVSFIsNotXML (treat user text as plain text)
                while (!(bool)voice.WaitUntilDone(50))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        voice.Speak(string.Empty, 3); // Async | PurgeBeforeSpeak
                        voice.WaitUntilDone(500);
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                // Close flushes the samples and finalizes the RIFF data sizes before reading.
                stream.Close();
                streamOpen = false;
                var samples = WavDecoder.Decode(File.ReadAllBytes(outputPath));
                if (samples.Length == 0)
                    throw new AtisBuilderException("Windows text-to-speech returned empty audio.");

                var pcm = new byte[samples.Length * sizeof(short)];
                Buffer.BlockCopy(samples, 0, pcm, 0, pcm.Length);
                return pcm;
            }
            finally
            {
                if (streamOpen)
                {
                    try { stream.Close(); } catch (COMException) { }
                }

                ReleaseComObject(stream);
                try { File.Delete(outputPath); } catch (IOException) { }
            }
        }
        finally
        {
            ReleaseComObject(voice);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void SelectWindowsVoice(dynamic voice, string? voiceSelector)
    {
        if (string.IsNullOrWhiteSpace(voiceSelector) ||
            string.Equals(voiceSelector, "Default", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        dynamic tokens = voice.GetVoices();
        try
        {
            for (var i = 0; i < (int)tokens.Count; i++)
            {
                dynamic token = tokens.Item(i);
                try
                {
                    var description = (string?)token.GetDescription();
                    var tokenId = (string?)token.Id;
                    if (string.Equals(description, voiceSelector, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(tokenId, voiceSelector, StringComparison.OrdinalIgnoreCase))
                    {
                        voice.Voice = token;
                        return;
                    }
                }
                finally
                {
                    ReleaseComObject(token);
                }
            }

            Log.Warning("Windows voice {Voice} is not installed; using the system default", voiceSelector);
        }
        finally
        {
            ReleaseComObject(tokens);
        }
    }

    [SupportedOSPlatform("windows")]
    private static Task<T> RunSta<T>(Func<T> action)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.SetResult(action());
            }
            catch (OperationCanceledException ex)
            {
                completion.SetCanceled(ex.CancellationToken);
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        }) { IsBackground = true, Name = "Windows TTS" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    [SupportedOSPlatform("windows")]
    private static object CreateComObject(string progId) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(progId, true)!)
        ?? throw new InvalidOperationException($"Could not create {progId}.");

    [SupportedOSPlatform("windows")]
    private static void ReleaseComObject(object value)
    {
        if (Marshal.IsComObject(value))
            Marshal.ReleaseComObject(value);
    }

    private static async Task<byte[]> ReadPcm(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (!string.Equals(mediaType, "application/octet-stream", StringComparison.OrdinalIgnoreCase))
            throw new AtisBuilderException($"The CAN TTS service returned an unexpected response type ({mediaType}).");

        var pcm = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (pcm.Length == 0 || pcm.Length % 2 != 0 || pcm.Length > MaxPcmBytes)
            throw new AtisBuilderException("The CAN TTS service returned invalid audio.");

        return pcm; // 48 kHz, mono, signed 16-bit little-endian.
    }

    private static async Task<string> ReadError(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.String)
            {
                return error.GetString() ?? response.ReasonPhrase ?? "";
            }
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException or InvalidOperationException)
        {
            // Not a JSON error body.
        }

        return response.ReasonPhrase ?? "";
    }

    private static string ReadUrl(string variable, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(variable)?.Trim();
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri.ToString()
            : fallback;
    }
}
