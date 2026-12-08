using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CanAtis.Atis;
using CanAtis.Config;
using CanAtis.Profiles.Models;
using CanAtis.TextToSpeech;
using Xunit;

namespace CanAtis.Desktop.Tests.TextToSpeech;

public class TextToSpeechServiceTests
{
    [Fact]
    public void PrepareText_KeepsAsciiAndReplacesBrackets()
    {
        var text = TextToSpeechService.PrepareText("  INFORMATION ALPHA [:nh] WIND 090 AT 5.\r\n ");
        Assert.Equal("INFORMATION ALPHA  :nh  WIND 090 AT 5.", text);
    }

    [Fact]
    public void PrepareText_StripsAccentsAndNormalizesSpaces()
    {
        Assert.Equal("CAFE ONE", TextToSpeechService.PrepareText("CAFÉ ONE"));
    }

    [Fact]
    public void PrepareText_RejectsTextWithNothingSpeakable()
    {
        Assert.Throws<AtisBuilderException>(() => TextToSpeechService.PrepareText("[ ]́"));
    }

    [Fact]
    public void PrepareText_RejectsChinese()
    {
        Assert.Throws<AtisBuilderException>(() => TextToSpeechService.PrepareText("广州 INFORMATION ALPHA"));
    }

    [Fact]
    public async Task RequestAudio_PostsCanTtsRequestAndReturnsPcm()
    {
        using var server = new FakeTtsServer();
        string? body = null;
        var serve = server.Serve(async ctx =>
        {
            // Voices request.
            ctx.Response.ContentType = "application/json";
            await Write(ctx, Encoding.UTF8.GetBytes("""[{"name":"Huge Harry","id":"huge-harry"}]"""));
        }, async ctx =>
        {
            using var reader = new StreamReader(ctx.Request.InputStream);
            body = await reader.ReadToEndAsync();
            ctx.Response.ContentType = "application/octet-stream";
            await Write(ctx, [1, 0, 2, 0]);
        });

        var service = server.CreateService(new AppConfig { UserId = "1234", PasswordDecrypted = "secret" });
        await service.Initialize();
        Assert.Contains(service.VoiceList, v => v.Id == "huge-harry");
        if (OperatingSystem.IsWindows())
            Assert.Contains(service.VoiceList, v => v.Id == TextToSpeechService.WindowsDefaultVoiceId);

        var station = new AtisStation { Identifier = "ZGGG", Name = "Test" };
        station.AtisVoice.Voice = "Huge Harry";
        station.AtisVoice.SpeechRate = 200;
        var audio = await service.RequestAudio("GUANGZHOU INFORMATION ALPHA.", station, 'A', CancellationToken.None);
        await serve;

        Assert.Equal(new byte[] { 1, 0, 2, 0 }, audio);
        using var doc = JsonDocument.Parse(body!);
        var root = doc.RootElement;
        Assert.Equal("GUANGZHOU INFORMATION ALPHA.", root.GetProperty("text").GetString());
        Assert.Equal("huge-harry", root.GetProperty("voice").GetString());
        Assert.Equal(200, root.GetProperty("speechRate").GetInt32());
        Assert.Equal("1234", root.GetProperty("cid").GetString());
        Assert.Equal("secret", root.GetProperty("password").GetString());
    }

    [Fact]
    public async Task RequestAudio_ReportsRejectedCredentials()
    {
        using var server = new FakeTtsServer();
        var serve = server.Serve(async ctx =>
        {
            ctx.Response.StatusCode = 401;
            ctx.Response.ContentType = "application/json";
            await Write(ctx, Encoding.UTF8.GetBytes("""{"error":"Invalid CAN credentials"}"""));
        });

        var service = server.CreateService(new AppConfig { UserId = "1234", PasswordDecrypted = "wrong" });
        var ex = await Assert.ThrowsAsync<AtisBuilderException>(() => service.RequestAudio("WIND CALM.",
            new AtisStation { Identifier = "ZGGG", Name = "Test" }, 'A', CancellationToken.None));
        await serve;
        Assert.Contains("CAN ID", ex.Message);
    }

    [Fact]
    public async Task RequestAudio_RequiresCredentials()
    {
        var service = new TextToSpeechService(new AppConfig());
        await Assert.ThrowsAsync<AtisBuilderException>(() => service.RequestAudio("WIND CALM.",
            new AtisStation { Identifier = "ZGGG", Name = "Test" }, 'A', CancellationToken.None));
    }

    [Fact]
    public void TryResolveWindowsVoice_DistinguishesWindowsAndCanVoices()
    {
        var service = new TextToSpeechService(new AppConfig());

        Assert.False(service.TryResolveWindowsVoice(null, out _));
        Assert.False(service.TryResolveWindowsVoice("Default", out _));
        Assert.False(service.TryResolveWindowsVoice("Huge Harry", out _));

        Assert.True(service.TryResolveWindowsVoice(TextToSpeechService.WindowsDefaultVoiceName, out var defaultVoice));
        Assert.Null(defaultVoice);

        Assert.True(service.TryResolveWindowsVoice(TextToSpeechService.WindowsDefaultVoiceId, out var defaultIdVoice));
        Assert.Null(defaultIdVoice);

        Assert.True(service.TryResolveWindowsVoice("Windows: Microsoft Zira Desktop", out var namedVoice));
        Assert.Equal("Microsoft Zira Desktop", namedVoice);
    }

    [Fact]
    public void WindowsSapi_FormatConstantIs48kHz16BitMono()
    {
        if (!OperatingSystem.IsWindows())
            return;

        dynamic stream = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpFileStream", true)!)!;
        try
        {
            stream.Format.Type = TextToSpeechService.Saft48kHz16BitMono;
            dynamic waveFormat = stream.Format.GetWaveFormatEx();
            try
            {
                Assert.Equal(1, (int)waveFormat.Channels);
                Assert.Equal(48000, (int)waveFormat.SamplesPerSec);
                Assert.Equal(16, (int)waveFormat.BitsPerSample);
            }
            finally
            {
                if (Marshal.IsComObject(waveFormat))
                    Marshal.ReleaseComObject(waveFormat);
            }
        }
        finally
        {
            if (Marshal.IsComObject(stream))
                Marshal.ReleaseComObject(stream);
        }
    }

    [Fact]
    public async Task WindowsSapi_GeneratesNonSilentPcmWithoutCredentials()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var service = new TextToSpeechService(new AppConfig());
        var station = new AtisStation { Identifier = "ZGGG", Name = "Test" };
        station.AtisVoice.Voice = TextToSpeechService.WindowsDefaultVoiceName;

        var audio = await service.RequestAudio("Airport information alpha. Wind calm.",
            station, 'A', CancellationToken.None);

        Assert.NotNull(audio);
        Assert.True(audio.Length > 9600);
        Assert.Equal(0, audio.Length % 2);
        Assert.Contains(audio, sample => sample != 0);
    }

    [Fact]
    public async Task WindowsSapi_AllowsNonAsciiText()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var service = new TextToSpeechService(new AppConfig());
        var station = new AtisStation { Identifier = "ZGGG", Name = "Test" };
        station.AtisVoice.Voice = TextToSpeechService.WindowsDefaultVoiceName;

        var audio = await service.RequestAudio("广州通播 Alpha.", station, 'A', CancellationToken.None);

        Assert.NotNull(audio);
        Assert.True(audio.Length > 0);
        Assert.Equal(0, audio.Length % 2);
    }

    private static async Task Write(HttpListenerContext ctx, byte[] bytes)
    {
        ctx.Response.ContentLength64 = bytes.Length;
        await ctx.Response.OutputStream.WriteAsync(bytes);
        ctx.Response.Close();
    }

    private sealed class FakeTtsServer : IDisposable
    {
        private static readonly object s_envLock = new();
        private readonly HttpListener _listener = new();
        private readonly string _baseUrl;

        public FakeTtsServer()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _baseUrl = $"http://localhost:{port}/";
            _listener.Prefixes.Add(_baseUrl);
            _listener.Start();
        }

        public TextToSpeechService CreateService(IAppConfig config)
        {
            // The endpoints are read once in the constructor; restore whatever was set before.
            lock (s_envLock)
            {
                var previousUrl = Environment.GetEnvironmentVariable("CAN_TTS_URL");
                var previousVoicesUrl = Environment.GetEnvironmentVariable("CAN_TTS_VOICES_URL");
                Environment.SetEnvironmentVariable("CAN_TTS_URL", _baseUrl + "speech/synthesize");
                Environment.SetEnvironmentVariable("CAN_TTS_VOICES_URL", _baseUrl + "speech/voices");
                try
                {
                    return new TextToSpeechService(config);
                }
                finally
                {
                    Environment.SetEnvironmentVariable("CAN_TTS_URL", previousUrl);
                    Environment.SetEnvironmentVariable("CAN_TTS_VOICES_URL", previousVoicesUrl);
                }
            }
        }

        public async Task Serve(params Func<HttpListenerContext, Task>[] handlers)
        {
            foreach (var handler in handlers)
                await handler(await _listener.GetContextAsync());
        }

        public void Dispose() => _listener.Close();
    }
}
