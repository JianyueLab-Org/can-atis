// <copyright file="ServerDirectory.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Serilog;

namespace CanAtis.Config;

/// <summary>
/// One FSD or voice endpoint from the CAN server directory.
/// </summary>
/// <param name="Name">The display name.</param>
/// <param name="Host">The host name.</param>
/// <param name="Port">The TCP port.</param>
/// <param name="Location">The location shown next to the name, may be empty.</param>
public sealed record ServerEntry(string Name, string Host, int Port, string Location)
{
    /// <summary>
    /// Gets the text shown in the server drop-down.
    /// </summary>
    public string Label => $"{Name}{(Location.Length > 0 ? " · " + Location : "")} ({Host}:{Port})";

    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>
/// The FSD and voice servers published by the CAN server directory.
/// </summary>
/// <param name="Audio">The Mumble voice servers.</param>
/// <param name="Fsd">The FSD servers.</param>
public sealed record ServerList(IReadOnlyList<ServerEntry> Audio, IReadOnlyList<ServerEntry> Fsd);

/// <summary>
/// Reads the public CAN server directory, the same one the CAN pilot client uses.
/// </summary>
public static class ServerDirectory
{
    /// <summary>
    /// The URL of the server directory.
    /// </summary>
    public const string DefaultUrl = "https://api.ceruleanavi.net/api/v1/servers";

    /// <summary>
    /// The default FSD host, used when nothing else is configured.
    /// </summary>
    public const string DefaultFsdHost = "fsd.ceruleanavi.net";

    /// <summary>
    /// The default FSD port.
    /// </summary>
    public const int DefaultFsdPort = 6809;

    /// <summary>
    /// The default Mumble voice host.
    /// </summary>
    public const string DefaultAudioHost = "audio.ceruleanavi.net";

    /// <summary>
    /// The default Mumble voice port.
    /// </summary>
    public const int DefaultAudioPort = 64738;

    /// <summary>
    /// Parses a server directory response.
    /// </summary>
    /// <param name="payload">The response body.</param>
    /// <returns>The servers it lists.</returns>
    /// <exception cref="FormatException">The response is not a valid server directory.</exception>
    public static ServerList Parse(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.Number
            || !status.TryGetInt32(out var code) || code != 200
            || !payload.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("Invalid server directory response");
        }

        return new ServerList(Read(data, "audio"), Read(data, "fsd"));
    }

    /// <summary>
    /// Downloads the server directory.
    /// </summary>
    /// <param name="cancellation">A cancellation token.</param>
    /// <returns>The servers, or <c>null</c> when the directory could not be loaded.</returns>
    public static async Task<ServerList?> FetchAsync(CancellationToken cancellation = default)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; CanAtis/1.0)");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            using var response = await client.GetAsync(DefaultUrl, cancellation).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellation)
                .ConfigureAwait(false);
            return Parse(document.RootElement);
        }
        catch (Exception e)
        {
            Log.Warning("Could not load the CAN server directory: {Message}", e.Message);
            return null;
        }
    }

    /// <summary>
    /// Checks that a host from the server directory or the config file is a bare DNS name or IP address.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>Whether it can be used as an endpoint host.</returns>
    public static bool IsValidHost(string? host) =>
        Uri.CheckHostName(host) is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6;

    private static List<ServerEntry> Read(JsonElement data, string kind)
    {
        var list = new List<ServerEntry>();
        if (!data.TryGetProperty(kind, out var rows) || rows.ValueKind != JsonValueKind.Array)
            return list;

        var seen = new HashSet<(string, int)>();
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object)
                continue;
            if (!row.TryGetProperty("kind", out var k) || k.ValueKind != JsonValueKind.String || k.GetString() != kind)
                continue;

            var name = String(row, "name").Trim();
            var host = String(row, "host").Trim();
            if (name.Length == 0 || !IsValidHost(host))
                continue;
            if (!row.TryGetProperty("port", out var p) || p.ValueKind != JsonValueKind.Number ||
                !p.TryGetInt32(out var port) || port is < 1 or > 65535)
            {
                continue;
            }

            if (!seen.Add((host, port)))
                continue;

            list.Add(new ServerEntry(name, host, port, String(row, "location").Trim()));
        }

        return list;
    }

    private static string String(JsonElement row, string property) =>
        row.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
}
