// <copyright file="SettingsDialogViewModel.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using System.Threading.Tasks;
using ReactiveUI;
using Can.Network;
using CanAtis.Config;
using CanAtis.Events;
using CanAtis.Events.EventBus;

namespace CanAtis.Ui.ViewModels;

/// <summary>
/// Represents the view model for the settings dialog, managing user settings and interaction logic.
/// </summary>
public class SettingsDialogViewModel : ReactiveViewModelBase, IDisposable
{
    private readonly IAppConfig _appConfig;
    private string? _name;
    private string? _userId;
    private string? _password;
    private bool _muteOwnAtisUpdateSound;
    private bool _muteSharedAtisUpdateSound;
    private bool _autoFetchAtisLetter;
    private bool _autoFetchDatis;
    private bool _stationListOnTop;
    private IReadOnlyList<ServerEntry> _fsdServers = [];
    private IReadOnlyList<ServerEntry> _audioServers = [];
    private ServerEntry? _selectedFsdServer;
    private ServerEntry? _selectedAudioServer;
    private string _serverStatus = "正在获取服务器列表……";

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsDialogViewModel"/> class.
    /// </summary>
    /// <param name="appConfig">The application configuration interface providing settings for the view model.</param>
    public SettingsDialogViewModel(IAppConfig appConfig)
    {
        _appConfig = appConfig;

        Name = _appConfig.Name;
        UserId = _appConfig.UserId;
        Password = _appConfig.PasswordDecrypted;
        MuteOwnAtisUpdateSound = _appConfig.MuteOwnAtisUpdateSound;
        MuteSharedAtisUpdateSound = _appConfig.MuteSharedAtisUpdateSound;
        AutoFetchAtisLetter = _appConfig.AutoFetchAtisLetter;
        AutoFetchDatis = _appConfig.AutoFetchDatis;
        StationListOnTop = _appConfig.StationListOnTop;

        SetServerChoices(null, _appConfig.FsdHost, _appConfig.FsdPort, _appConfig.AudioHost, _appConfig.AudioPort);

        SaveSettingsCommand = ReactiveCommand.Create<ICloseable>(SaveSettings);
        RefreshServersCommand = ReactiveCommand.CreateFromTask(RefreshServersAsync);
        RefreshServersCommand.Execute().Subscribe(_ => { }, _ => { });
    }

    /// <summary>
    /// Gets the command that reloads the CAN server directory.
    /// </summary>
    public ReactiveCommand<Unit, Unit> RefreshServersCommand { get; }

    /// <summary>
    /// Gets the FSD servers the user can pick from.
    /// </summary>
    public IReadOnlyList<ServerEntry> FsdServers
    {
        get => _fsdServers;
        private set => this.RaiseAndSetIfChanged(ref _fsdServers, value);
    }

    /// <summary>
    /// Gets the voice servers the user can pick from.
    /// </summary>
    public IReadOnlyList<ServerEntry> AudioServers
    {
        get => _audioServers;
        private set => this.RaiseAndSetIfChanged(ref _audioServers, value);
    }

    /// <summary>
    /// Gets or sets the selected FSD server.
    /// </summary>
    public ServerEntry? SelectedFsdServer
    {
        get => _selectedFsdServer;
        set => this.RaiseAndSetIfChanged(ref _selectedFsdServer, value);
    }

    /// <summary>
    /// Gets or sets the selected voice server.
    /// </summary>
    public ServerEntry? SelectedAudioServer
    {
        get => _selectedAudioServer;
        set => this.RaiseAndSetIfChanged(ref _selectedAudioServer, value);
    }

    /// <summary>
    /// Gets the server directory status line.
    /// </summary>
    public string ServerStatus
    {
        get => _serverStatus;
        private set => this.RaiseAndSetIfChanged(ref _serverStatus, value);
    }

    /// <summary>
    /// Gets the command used to save the user settings and close the associated dialog.
    /// </summary>
    public ReactiveCommand<ICloseable, Unit> SaveSettingsCommand { get; }

    /// <summary>
    /// Gets or sets a value indicating whether station navigation is displayed along the top.
    /// </summary>
    public bool StationListOnTop
    {
        get => _stationListOnTop;
        set => this.RaiseAndSetIfChanged(ref _stationListOnTop, value);
    }

    /// <summary>
    /// Gets or sets the name associated with the current user configuration.
    /// </summary>
    public string? Name
    {
        get => _name;
        set => this.RaiseAndSetIfChanged(ref _name, value);
    }

    /// <summary>
    /// Gets or sets the user ID.
    /// </summary>
    public string? UserId
    {
        get => _userId;
        set => this.RaiseAndSetIfChanged(ref _userId, value);
    }

    /// <summary>
    /// Gets or sets the decrypted password associated with the settings dialog.
    /// </summary>
    public string? Password
    {
        get => _password;
        set => this.RaiseAndSetIfChanged(ref _password, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether notification sounds for the user's own ATIS updates should be muted.
    /// </summary>
    public bool MuteOwnAtisUpdateSound
    {
        get => _muteOwnAtisUpdateSound;
        set => this.RaiseAndSetIfChanged(ref _muteOwnAtisUpdateSound, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether notification sounds for shared ATIS updates should be muted.
    /// </summary>
    public bool MuteSharedAtisUpdateSound
    {
        get => _muteSharedAtisUpdateSound;
        set => this.RaiseAndSetIfChanged(ref _muteSharedAtisUpdateSound, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether to automatically fetch real-world ATIS letter.
    /// </summary>
    public bool AutoFetchAtisLetter
    {
        get => _autoFetchAtisLetter;
        set => this.RaiseAndSetIfChanged(ref _autoFetchAtisLetter, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether to automatically fetch and populate real-world D-ATIS data.
    /// When enabled, <see cref="AutoFetchAtisLetter"/> is forced on.
    /// </summary>
    public bool AutoFetchDatis
    {
        get => _autoFetchDatis;
        set
        {
            this.RaiseAndSetIfChanged(ref _autoFetchDatis, value);
            if (value)
            {
                AutoFetchAtisLetter = true;
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        SaveSettingsCommand.Dispose();
        RefreshServersCommand.Dispose();

        GC.SuppressFinalize(this);
    }

    private void SaveSettings(ICloseable window)
    {
        _appConfig.Name = Name ?? "";
        _appConfig.UserId = UserId?.Trim() ?? "";
        _appConfig.PasswordDecrypted = Password?.Trim() ?? "";
        _appConfig.MuteOwnAtisUpdateSound = MuteOwnAtisUpdateSound;
        _appConfig.MuteSharedAtisUpdateSound = MuteSharedAtisUpdateSound;
        _appConfig.AutoFetchAtisLetter = AutoFetchAtisLetter;
        _appConfig.AutoFetchDatis = AutoFetchDatis;
        _appConfig.StationListOnTop = StationListOnTop;
        if (SelectedFsdServer is { } fsd)
        {
            _appConfig.FsdHost = fsd.Host;
            _appConfig.FsdPort = fsd.Port;
        }

        if (SelectedAudioServer is { } audio)
        {
            _appConfig.AudioHost = audio.Host;
            _appConfig.AudioPort = audio.Port;
        }

        _appConfig.NetworkRating = NetworkRating.Obs;

        _appConfig.SaveConfig();

        EventBus.Instance.Publish(new GeneralSettingsUpdated());

        window.Close();
    }

    private static IReadOnlyList<ServerEntry> Choices(IReadOnlyList<ServerEntry>? rows, string host, int port,
        string defaultHost, int defaultPort)
    {
        var choices = rows?.ToList() ?? [];
        if (choices.Count == 0)
            choices.Add(new ServerEntry("CAN 默认服务器", defaultHost, defaultPort, ""));
        if (!choices.Any(s => s.Host == host && s.Port == port))
            choices.Add(new ServerEntry("当前配置", host, port, ""));
        return choices;
    }

    private async Task RefreshServersAsync()
    {
        ServerStatus = "正在获取服务器列表……";
        var list = await ServerDirectory.FetchAsync();

        // Keep whatever the user has picked in the dialog so far, not what was saved.
        var fsd = SelectedFsdServer;
        var audio = SelectedAudioServer;
        SetServerChoices(list, fsd?.Host ?? _appConfig.FsdHost, fsd?.Port ?? _appConfig.FsdPort,
            audio?.Host ?? _appConfig.AudioHost, audio?.Port ?? _appConfig.AudioPort);
        ServerStatus = list is null
            ? "服务器列表获取失败，保留当前服务器，可稍后重试。"
            : "请选择 FSD 和语音服务器，下次连接时生效。";
    }

    private void SetServerChoices(ServerList? list, string fsdHost, int fsdPort, string audioHost, int audioPort)
    {
        FsdServers = Choices(list?.Fsd, fsdHost, fsdPort, ServerDirectory.DefaultFsdHost,
            ServerDirectory.DefaultFsdPort);
        AudioServers = Choices(list?.Audio, audioHost, audioPort, ServerDirectory.DefaultAudioHost,
            ServerDirectory.DefaultAudioPort);
        SelectedFsdServer = FsdServers.FirstOrDefault(s => s.Host == fsdHost && s.Port == fsdPort);
        SelectedAudioServer = AudioServers.FirstOrDefault(s => s.Host == audioHost && s.Port == audioPort);
    }
}
