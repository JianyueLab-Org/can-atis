// <copyright file="NetworkConnection.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Disposables;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using Serilog;
using Can.Network;
using Can.Network.PDU;
using CanAtis.Config;
using CanAtis.Events;
using CanAtis.Events.EventBus;
using CanAtis.Io;
using CanAtis.NavData;
using CanAtis.Profiles.Models;
using CanAtis.Utils.MachineInfo;
using CanAtis.Weather;
using CanAtis.Weather.Decoder.Entity;

namespace CanAtis.Networking;

/// <summary>
/// Represents a connection to the CAN network. Implements <see cref="INetworkConnection"/>.
/// </summary>
public class NetworkConnection : INetworkConnection, IDisposable
{
    private const string ClientName = "Cerulean Aviation Network ATIS";
    // Must match can-fsd's approved CAN ATIS client identity. The wire format
    // writes this value as hexadecimal, so 0x0001 becomes the expected 0001.
    private const ushort ClientId = 0x0001;

    private readonly AtisStation? _atisStation;
    private readonly FsdSession _fsdSession;
    private readonly ClientProperties _clientProperties;
    private readonly IAppConfig _appConfig;
    private readonly IAppConfigurationProvider _appConfigurationProvider;
    private readonly IMetarRepository _metarRepository;
    private readonly IDownloader _downloader;
    private readonly System.Timers.Timer _fsdPositionUpdateTimer;
    private readonly string _uniqueDeviceIdentifier;
    private readonly List<string> _subscribers = [];
    private readonly List<string> _euroscopeSubscribers = [];
    private readonly List<string> _clientCapabilitiesReceived = [];
    private readonly Airport? _airportData;
    private readonly int _fsdFrequency;
    private readonly Weather.Decoder.MetarDecoder _metarDecoder = new();
    private readonly CompositeDisposable _disposables = [];
    private string? _publicIp;
    private string? _previousMetar;
    private bool _isCallsignInUse;
    private DecodedMetar? _decodedMetar;
    private bool _loginConfirmed;
    private string? _pendingPing;
    private long _pingStarted;
    private long _lastPong;

    /// <inheritdoc />
    public double? LatencyMs => IsConnected && _lastPong != 0 &&
        System.Diagnostics.Stopwatch.GetElapsedTime(_lastPong).TotalSeconds < 45 ? _latencyMs : null;

    private double? _latencyMs;

    /// <summary>
    /// Initializes a new instance of the <see cref="NetworkConnection"/> class.
    /// </summary>
    /// <param name="station">The ATIS station configuration.</param>
    /// <param name="appConfig">The application configuration interface.</param>
    /// <param name="authTokenManager">The authentication token manager used for managing tokens.</param>
    /// <param name="metarRepository">The METAR repository for weather data integration.</param>
    /// <param name="downloader">The downloader used for fetching remote resources.</param>
    /// <param name="navDataRepository">The navigation data repository to retrieve airport data.</param>
    public NetworkConnection(AtisStation station, IAppConfig appConfig, IAuthTokenManager authTokenManager,
        IAppConfigurationProvider appConfigProvider,
        IMetarRepository metarRepository, IDownloader downloader, INavDataRepository navDataRepository)
    {
        ArgumentNullException.ThrowIfNull(station);

        _atisStation = station;
        _appConfig = appConfig;
        _appConfigurationProvider = appConfigProvider;
        _metarRepository = metarRepository;
        _downloader = downloader;

        _clientProperties = new ClientProperties(ClientName,
            Assembly.GetExecutingAssembly().GetName().Version ??
            throw new ApplicationException("Application version not found"));

        _airportData = navDataRepository.GetAirport(station.Identifier ??
                                                    throw new ApplicationException("Airport identifier not found: " +
                                                        station.Identifier));

        _fsdFrequency = (int)((_atisStation.Frequency / 1000) - 100000);

        Callsign = station.AtisType switch
        {
            AtisType.Combined => station.Identifier + "_ATIS",
            AtisType.Departure => station.Identifier + "_D_ATIS",
            AtisType.Arrival => station.Identifier + "_A_ATIS",
            _ => throw new Exception("Unknown AtisType: " + station.AtisType),
        };

        _uniqueDeviceIdentifier = (Callsign.Sum(c => c) * 7919).ToString();

        _fsdPositionUpdateTimer = new System.Timers.Timer();
        _fsdPositionUpdateTimer.Interval = 15000; // 15 seconds
        _fsdPositionUpdateTimer.Elapsed += OnFsdPositionUpdateTimerElapsed;

        _fsdSession = new FsdSession(_clientProperties, SynchronizationContext.Current ?? throw new InvalidOperationException())
        {
            IgnoreUnknownPackets = true
        };
        _fsdSession.NetworkConnected += OnNetworkConnected;
        _fsdSession.NetworkDisconnected += OnNetworkDisconnected;
        _fsdSession.NetworkConnectionFailed += OnNetworkConnectionFailed;
        _fsdSession.NetworkError += OnNetworkError;
        _fsdSession.ProtocolErrorReceived += OnProtocolErrorReceived;
        _fsdSession.ServerIdentificationReceived += OnServerIdentificationReceived;
        _fsdSession.ClientQueryReceived += OnClientQueryReceived;
        _fsdSession.ClientQueryResponseReceived += OnClientQueryResponseReceived;
        _fsdSession.KillRequestReceived += OnKillRequestReceived;
        _fsdSession.TextMessageReceived += OnTextMessageReceived;
        _fsdSession.AtcPositionReceived += OnATCPositionReceived;
        _fsdSession.DeleteAtcReceived += OnDeleteATCReceived;
        _fsdSession.ChangeServerReceived += OnChangeServerReceived;
        _fsdSession.PongReceived += OnPongReceived;
        _fsdSession.AcarsResponseReceived += OnMetarResponseReceived;
        _fsdSession.RawDataReceived += OnRawDataReceived;
        _fsdSession.RawDataSent += OnRawDataSent;

        _disposables.Add(EventBus.Instance.Subscribe<MetarReceived>(evt =>
        {
            if (evt.Metar.Icao == station.Identifier)
            {
                var isNewMetar = !string.IsNullOrEmpty(_previousMetar) &&
                                 evt.Metar.RawMetar?.Trim() != _previousMetar?.Trim();
                if (_previousMetar != evt.Metar.RawMetar)
                {
                    MetarResponseReceived(this, new MetarResponseReceived(evt.Metar, isNewMetar));
                    _previousMetar = evt.Metar.RawMetar;
                    _decodedMetar = evt.Metar;
                }
            }
        }));

        _disposables.Add(EventBus.Instance.Subscribe<SessionEnded>(_ => { Disconnect(); }));
    }

    /// <inheritdoc />
    public event EventHandler NetworkConnected = (_, _) => { };

    /// <inheritdoc />
    public event EventHandler<NetworkDisconnectedReceived> NetworkDisconnected = (_, _) => { };

    /// <inheritdoc />
    public event EventHandler NetworkConnectionFailed = (_, _) => { };

    /// <inheritdoc />
    public event EventHandler<MetarResponseReceived> MetarResponseReceived = (_, _) => { };

    /// <inheritdoc />
    public event EventHandler<NetworkErrorReceived> NetworkErrorReceived = (_, _) => { };

    /// <inheritdoc />
    public event EventHandler<KillRequestReceived> KillRequestReceived = (_, _) => { };

    /// <inheritdoc />
    public event EventHandler<ClientEventArgs<string>> ChangeServerReceived = (_, _) => { };

    /// <inheritdoc />
    public event EventHandler PongReceived = (_, _) => { };

    /// <inheritdoc />
    public string Callsign { get; }

    /// <inheritdoc />
    public bool IsConnected => _fsdSession.Connected;

    /// <inheritdoc />
    public void Dispose()
    {
        _disposables.Dispose();
        Disconnect();
        _fsdPositionUpdateTimer.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc />
    public async Task Connect(string? serverAddress = null)
    {
        ArgumentNullException.ThrowIfNull(_atisStation);
        _loginConfirmed = false;
        _latencyMs = null;
        _lastPong = 0;
        var host = serverAddress ?? _appConfig.FsdHost;
        Log.Information("FSD connecting: {Callsign} {Host}:{Port}", Callsign, host, _appConfig.FsdPort);

        _fsdSession.Connect(host, _appConfig.FsdPort);
        _previousMetar = "";

        ArgumentNullException.ThrowIfNull(_atisStation.Identifier);
    }

    /// <inheritdoc />
    public async Task ChangeServer(string serverAddress)
    {
        if (!_fsdSession.Connected)
            return;

        // Get the token for the new login before leaving the old server.
        _fsdSession.SendPdu(new PDUDeleteATC(Callsign, _appConfig.UserId.Trim()));
        _fsdPositionUpdateTimer.Stop();
        _previousMetar = "";
        _clientCapabilitiesReceived.Clear();
        _subscribers.Clear();
        _euroscopeSubscribers.Clear();

        // The login is sent once the new server identifies itself, see OnServerIdentificationReceived.
        _fsdSession.ChangeServer(serverAddress, _appConfig.FsdPort);
    }

    /// <inheritdoc />
    public void Disconnect()
    {
        _loginConfirmed = false;
        _latencyMs = null;
        _fsdSession.SendPdu(new PDUDeleteATC(Callsign, _appConfig.UserId.Trim()));
        _fsdSession.Disconnect();
        _fsdPositionUpdateTimer.Stop();
        _previousMetar = "";
        _clientCapabilitiesReceived.Clear();
        _subscribers.Clear();
        _euroscopeSubscribers.Clear();
    }

    /// <inheritdoc />
    public void SendSubscriberNotification(char currentAtisLetter)
    {
        if (_decodedMetar == null)
            return;

        if (_atisStation == null)
            return;

        foreach (var subscriber in _subscribers.ToList())
        {
            _fsdSession.SendPdu(new PDUTextMessage(Callsign, subscriber,
                $"***{_atisStation.Identifier.ToUpperInvariant()} ATIS UPDATE: {currentAtisLetter} " +
                $"{_decodedMetar.SurfaceWind?.RawValue?.Trim()} - {_decodedMetar.Pressure?.RawValue?.Trim()}"));
        }

        foreach (var subscriber in _euroscopeSubscribers.ToList())
        {
            _fsdSession.SendPdu(new PDUTextMessage(Callsign, subscriber,
                $"ATIS info:{_atisStation.Identifier.ToUpperInvariant()}:{currentAtisLetter}:"));
        }

        _fsdSession.SendPdu(new PDUClientQuery(Callsign, PDUBase.CLIENT_QUERY_BROADCAST_RECIPIENT,
            ClientQueryType.NewAtis,
            [$"{currentAtisLetter}:{_decodedMetar.SurfaceWind?.RawValue?.Trim()} {_decodedMetar.Pressure?.RawValue?.Trim()}"]));
    }

    private void OnDeleteATCReceived(object? sender, DataReceivedEventArgs<PDUDeleteATC> e)
    {
        _subscribers.Remove(e.Pdu.From.ToUpperInvariant());
        _euroscopeSubscribers.Remove(e.Pdu.From.ToUpperInvariant());
    }

    private void OnNetworkConnectionFailed(object? sender, NetworkEventArgs e)
    {
        NetworkConnectionFailed(this, EventArgs.Empty);
    }

    private void OnRawDataSent(object? sender, RawDataEventArgs e)
    {
        // Login PDUs contain the network password; never write them to disk.
        if (!e.Data.StartsWith("#AA", StringComparison.Ordinal) && !e.Data.StartsWith("#AP", StringComparison.Ordinal))
            Log.Debug(">> " + e.Data.Trim('\n').Trim('\r'));
    }

    private void OnRawDataReceived(object? sender, RawDataEventArgs e)
    {
        Log.Debug("<< " + e.Data.Trim('\n').Trim('\r'));
    }

    private void OnNetworkConnected(object? sender, NetworkEventArgs e)
    {
        // Not used
    }

    private void OnNetworkDisconnected(object? sender, NetworkEventArgs e)
    {
        _loginConfirmed = false;
        _latencyMs = null;
        _fsdPositionUpdateTimer.Stop();
        Log.Information("FSD disconnected: {Callsign}", Callsign);
        if (_atisStation?.Identifier != null)
            _metarRepository.RemoveMetar(_atisStation.Identifier);

        NetworkDisconnected(this, new NetworkDisconnectedReceived(_isCallsignInUse));
        _previousMetar = "";
    }

    private void OnNetworkError(object? sender, NetworkErrorEventArgs e)
    {
        if (e.Error.StartsWith("Parse error."))
        {
            Log.Warning(e.Error);
            return;
        }

        NetworkErrorReceived(this, new NetworkErrorReceived(e.Error));
    }

    private void OnProtocolErrorReceived(object? sender, DataReceivedEventArgs<PDUProtocolError> e)
    {
        switch (e.Pdu.ErrorType)
        {
            case NetworkError.CallsignInUse:
                _isCallsignInUse = true;
                NetworkErrorReceived(this, new NetworkErrorReceived("ATIS callsign already in use."));
                break;
            case NetworkError.UnauthorizedSoftware:
                NetworkErrorReceived(this, new NetworkErrorReceived("Unauthorized client software."));
                return;
            case NetworkError.InvalidLogon:
                NetworkErrorReceived(this, new NetworkErrorReceived("Invalid User ID or Password. Please try again."));
                break;
            case NetworkError.CertificateSuspended:
                NetworkErrorReceived(this, new NetworkErrorReceived("User suspended."));
                break;
            case NetworkError.RequestedLevelTooHigh:
                NetworkErrorReceived(this, new NetworkErrorReceived("Invalid Network Rating for User ID."));
                break;
            default:
                if (e.Pdu.Fatal)
                    NetworkErrorReceived(this, new NetworkErrorReceived(e.Pdu.Message));
                break;
        }
    }

    private void OnServerIdentificationReceived(object? sender, DataReceivedEventArgs<PDUServerIdentification> e)
    {
        SendClientIdentification();
        SendAddAtc();
        SendAtcPositionPacket();
        _fsdPositionUpdateTimer.Start();

        // Send a PING to the FSD server to check network connectivity.
        // This is a hack to verify if we are actually connected to the network.
        // If the server replies with a PONG, we can safely assume the connection is active.
        // Without this check, vATIS might assume the connection is successful and start
        // the ATIS build process, even if the connection was lost (e.g., due to a duplicate callsign).
        SendPing();
    }

    private void OnClientQueryReceived(object? sender, DataReceivedEventArgs<PDUClientQuery> e)
    {
        switch (e.Pdu.QueryType)
        {
            case ClientQueryType.Capabilities:
                _fsdSession.SendPdu(new PDUClientQueryResponse(Callsign, e.Pdu.From, ClientQueryType.Capabilities, [
                    "VERSION=1",
                    "ATCINFO=1"
                ]));
                break;
            case ClientQueryType.RealName:
                _fsdSession.SendPdu(new PDUClientQueryResponse(Callsign, e.Pdu.From, ClientQueryType.RealName, [
                    _appConfig.Name,
                    $"vATIS Connection " + _atisStation!.Identifier,
                    ((int)_appConfig.NetworkRating).ToString()
                ]));
                break;
            case ClientQueryType.Atis:
                _fsdSession.SendPdu(new PDUClientQueryResponse(Callsign, e.Pdu.From, ClientQueryType.Atis,
                    ["A", _atisStation?.AtisLetter.ToString() ?? string.Empty]));

                var num = 1;

                if (_atisStation != null && !string.IsNullOrEmpty(_atisStation.TextAtis))
                {
                    var collection = FormatAtisText(_atisStation.TextAtis, wrapMultiline: _atisStation.UseChineseAtis);
                    foreach (var line in collection)
                    {
                        num++;
                        _fsdSession.SendPdu(new PDUClientQueryResponse(Callsign, e.Pdu.From, ClientQueryType.Atis,
                            ["T", line.Replace(":", "").ToUpperInvariant()]));
                    }
                }

                num++;
                _fsdSession.SendPdu(new PDUClientQueryResponse(Callsign, e.Pdu.From, ClientQueryType.Atis,
                    ["E", num.ToString()]));

                break;
            case ClientQueryType.Inf:
                var msg =
                    $"CID={_appConfig.UserId.Trim()} {_clientProperties.Name} {_clientProperties.Version} IP={_publicIp} SYS_UID={_uniqueDeviceIdentifier} FSVER=N/A LT={_airportData?.Latitude} LO={_airportData?.Longitude} AL=0 {_appConfig.Name}";
                _fsdSession.SendPdu(new PDUTextMessage(Callsign, e.Pdu.From, msg));
                _fsdSession.SendPdu(new PDUClientQueryResponse(Callsign, e.Pdu.From, ClientQueryType.Inf, [msg]));
                break;
        }
    }

    private void OnClientQueryResponseReceived(object? sender, DataReceivedEventArgs<PDUClientQueryResponse> e)
    {
        switch (e.Pdu.QueryType)
        {
            case ClientQueryType.PublicIp:
                _publicIp = e.Pdu.Payload.Count > 0 ? e.Pdu.Payload[0] : "";
                break;
            case ClientQueryType.Capabilities:
                if (!_clientCapabilitiesReceived.Contains(e.Pdu.From))
                {
                    _clientCapabilitiesReceived.Add(e.Pdu.From);
                }

                if (e.Pdu.Payload.Contains("ONGOINGCOORD=1"))
                {
                    if (!_euroscopeSubscribers.Contains(e.Pdu.From))
                    {
                        _euroscopeSubscribers.Add(e.Pdu.From);
                    }
                }

                break;
        }
    }

    private void OnKillRequestReceived(object? sender, DataReceivedEventArgs<PDUKillRequest> e)
    {
        KillRequestReceived(this, new KillRequestReceived(e.Pdu.Reason));
        Disconnect();
    }

    private void OnTextMessageReceived(object? sender, DataReceivedEventArgs<PDUTextMessage> e)
    {
        var from = e.Pdu.From.ToUpperInvariant();
        var message = e.Pdu.Message.ToUpperInvariant();

        switch (message)
        {
            case "SUBSCRIBE":
                if (!_subscribers.Contains(from))
                {
                    _subscribers.Add(from);
                    _fsdSession.SendPdu(new PDUTextMessage(Callsign, from,
                        $"You are now subscribed to receive {Callsign} update notifications. To stop receiving these notifications, reply or send a private message to {Callsign} with the message UNSUBSCRIBE."));
                }
                else
                {
                    _fsdSession.SendPdu(new PDUTextMessage(Callsign, from,
                        $"You are already subscribed to {Callsign} update notifications. To stop receiving these notifications, reply or send a private message to {Callsign} with the message UNSUBSCRIBE."));
                }

                break;
            case "UNSUBSCRIBE":
                if (_subscribers.Contains(from))
                {
                    _subscribers.Remove(from);
                    _fsdSession.SendPdu(new PDUTextMessage(Callsign, from,
                        $"You have been unsubscribed from {Callsign} update notifications. You may subscribe again by sending a private message to {Callsign} with the message SUBSCRIBE."));
                }

                break;
        }
    }

    private void OnATCPositionReceived(object? sender, DataReceivedEventArgs<PDUATCPosition> e)
    {
        if (!_clientCapabilitiesReceived.Contains(e.Pdu.From))
        {
            _fsdSession.SendPdu(new PDUClientQuery(Callsign, e.Pdu.From, ClientQueryType.Capabilities, []));
        }
    }

    private void OnChangeServerReceived(object? sender, DataReceivedEventArgs<PDUChangeServer> e)
    {
        ChangeServerReceived(this, new ClientEventArgs<string>(e.Pdu.NewServer));
    }

    private void OnPongReceived(object? sender, DataReceivedEventArgs<PDUPong> e)
    {
        if (e.Pdu.From != PDUBase.SERVER_CALLSIGN || e.Pdu.TimeStamp != _pendingPing)
            return;
        _latencyMs = System.Diagnostics.Stopwatch.GetElapsedTime(_pingStarted).TotalMilliseconds;
        _lastPong = System.Diagnostics.Stopwatch.GetTimestamp();
        _pendingPing = null;
        PongReceived(this, EventArgs.Empty);
        if (_loginConfirmed)
            return;
        _loginConfirmed = true;
        Log.Information("FSD connected: {Callsign}, RTT {Latency:F0} ms", Callsign, _latencyMs);
        // Successfully received a PONG response from the FSD server.
        // We can now safely assume the connection to the FSD server is active.
        // Notify the client that the connection is established, allowing it to proceed with
        // building the ATIS.
        NetworkConnected(this, EventArgs.Empty);
        _isCallsignInUse = false;

        // Wait until we have established FSD connection to request METAR.
        if (_atisStation != null)
        {
            _fsdSession.SendPdu(new PDUMetarRequest(Callsign, _atisStation.Identifier));
        }
    }

    private void OnMetarResponseReceived(object? sender, DataReceivedEventArgs<PDUMetarResponse> e)
    {
        if (_atisStation == null || string.IsNullOrWhiteSpace(e.Pdu.Metar))
            return;

        try
        {
            var decoded = _metarDecoder.ParseNotStrict(e.Pdu.Metar);
            if (!string.Equals(decoded.Icao, _atisStation.Identifier,
                    StringComparison.OrdinalIgnoreCase))
                return;

            var isNew = !string.IsNullOrEmpty(_previousMetar) &&
                        !string.Equals(_previousMetar, decoded.RawMetar,
                            StringComparison.OrdinalIgnoreCase);
            _previousMetar = decoded.RawMetar;
            _decodedMetar = decoded;
            Log.Information("received METAR for {Station} from can-fsd", _atisStation.Identifier);
            MetarResponseReceived(this, new MetarResponseReceived(decoded, isNew));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "could not decode METAR received from can-fsd for {Station}",
                _atisStation.Identifier);
        }
    }

    private void OnFsdPositionUpdateTimerElapsed(object? sender, ElapsedEventArgs e)
    {
        if (!_fsdSession.Connected)
            return;
        SendAtcPositionPacket();
        SendPing();
    }

    private void SendPing()
    {
        _pendingPing = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        _pingStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        _fsdSession.SendPdu(new PDUPing(Callsign, PDUBase.SERVER_CALLSIGN, _pendingPing));
    }

    private void SendClientIdentification()
    {
        _fsdSession.SendPdu(new PDUClientIdentification(Callsign, ClientId, _clientProperties.Name,
            _clientProperties.Version.Major, _clientProperties.Version.Minor, _appConfig.UserId.Trim(),
            _uniqueDeviceIdentifier, ""));
    }

    private void SendAddAtc()
    {
        _fsdSession.SendPdu(new PDUAddATC(Callsign, _appConfig.Name, _appConfig.UserId.Trim(),
            _appConfig.PasswordDecrypted,
            // can-fsd uses protocol revision 100 for the classic CAN login.
            NetworkRating.Obs, ProtocolRevision.VatsimAuth));

        _fsdSession.SendPdu(new PDUClientQuery(Callsign, PDUBase.SERVER_CALLSIGN, ClientQueryType.PublicIp));
    }

    private void SendAtcPositionPacket()
    {
        if (_airportData == null)
            throw new ApplicationException("Airport data is null");

        _fsdSession.SendPdu(new PDUATCPosition(Callsign, _fsdFrequency, NetworkFacility.Atis, 50,
            NetworkRating.Obs, _airportData.Latitude, _airportData.Longitude));
    }

    /// <summary>
    /// Splits text ATIS into the lines sent in an FSD ATIS query response.
    /// </summary>
    /// <param name="atisText">The text ATIS.</param>
    /// <param name="wrapMultiline">When <c>true</c>, wraps each paragraph to 64 characters even if line breaks are already present.</param>
    /// <returns>The lines to send, wrapped to at most 64 characters unless <paramref name="wrapMultiline"/> is <c>false</c> and the text already has line breaks.</returns>
    public static List<string> FormatAtisText(string atisText, bool wrapMultiline = false)
    {
        if (!wrapMultiline && (atisText.Contains('\n') || atisText.Contains('\r')))
        {
            return [.. atisText.Split(["\r\n", "\n", "\r"], StringSplitOptions.None)];
        }
        // Break up each paragraph into lines of at most 64 characters. Prefer breaking at whitespace; Chinese text
        // has no spaces, so fall back to a hard break instead of dropping the start of the text.
        const int maxLineLength = 64;
        var lines = new List<string>();
        var paragraphs = atisText.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        foreach (var paragraph in paragraphs)
        {
            var remaining = paragraph.Trim();
            if (remaining.Length == 0)
            {
                if (paragraphs.Length > 1)
                    lines.Add(string.Empty);
                continue;
            }

            while (remaining.Length > maxLineLength)
            {
                var cut = remaining.LastIndexOf(' ', maxLineLength);
                if (cut <= 0)
                {
                    cut = maxLineLength;
                    if (char.IsHighSurrogate(remaining[cut - 1]))
                        cut--;
                }

                lines.Add(remaining[..cut].TrimEnd());
                remaining = remaining[cut..].TrimStart();
            }

            if (remaining.Length > 0)
                lines.Add(remaining);
        }

        return lines;
    }
}
