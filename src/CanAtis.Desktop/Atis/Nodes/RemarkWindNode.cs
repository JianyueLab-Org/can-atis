// <copyright file="RemarkWindNode.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using CanAtis.Atis.Extensions;
using CanAtis.Weather.Decoder.Entity;

namespace CanAtis.Atis.Nodes;

/// <summary>
/// Represents an ATIS node that provides the wind reported in the METAR remarks.
/// </summary>
public class RemarkWindNode : BaseNode<RemarkWind>
{
    /// <inheritdoc />
    public override void Parse(DecodedMetar metar)
    {
        var format = Station?.AtisFormat.RemarkWind;
        var wind = metar.RemarkWind;
        if (format == null || wind == null)
        {
            return;
        }

        var useChinese = Station?.UseChineseAtis == true;
        var direction = wind.Direction.HasValue ? $"{wind.Direction.Value:000}" : (useChinese ? "不定" : "VRB");
        var gust = wind.Gust.HasValue
            ? (useChinese ? $"，阵风{wind.Gust.Value:00}" : $"G{wind.Gust.Value:00}")
            : string.Empty;
        TextAtis = Apply(format.TextTemplate, wind.HeightFeet.ToString(), direction, $"{wind.Speed:00}{gust}");

        if (useChinese)
        {
            var zhDirection = wind.Direction.HasValue
                ? wind.Direction.Value.ToString("000").ToChineseSerialFormat() ?? string.Empty
                : "不定";
            var zhSpeed = wind.Speed.ToChineseSerialFormat(leadingZero: true);
            if (wind.Gust.HasValue)
            {
                zhSpeed += $"，阵风{wind.Gust.Value.ToChineseSerialFormat(leadingZero: true)}";
            }

            VoiceAtis = Apply(format.VoiceTemplate, wind.HeightFeet.ToChineseGroupForm(), zhDirection, zhSpeed);
            return;
        }

        var voiceDirection = wind.Direction.HasValue ? wind.Direction.Value.ToSerialFormat(leadingZero: true) : "variable";
        var voiceSpeed = wind.Speed.ToSerialFormat();
        if (wind.Gust.HasValue)
        {
            voiceSpeed += $" gusting {wind.Gust.Value.ToSerialFormat()}";
        }

        VoiceAtis = Apply(format.VoiceTemplate, wind.HeightFeet.ToSerialFormat(), voiceDirection, voiceSpeed);
    }

    /// <inheritdoc />
    public override string ParseVoiceVariables(RemarkWind node, string? format) =>
        throw new NotImplementedException();

    /// <inheritdoc />
    public override string ParseTextVariables(RemarkWind node, string? format) =>
        throw new NotImplementedException();

    private static string Apply(string? template, string height, string direction, string speed)
    {
        return (template ?? string.Empty)
            .Replace("{height}", height, StringComparison.OrdinalIgnoreCase)
            .Replace("{dir}", direction, StringComparison.OrdinalIgnoreCase)
            .Replace("{speed}", speed, StringComparison.OrdinalIgnoreCase);
    }
}
