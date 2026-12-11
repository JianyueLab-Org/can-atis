// <copyright file="TrendNode.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using CanAtis.Atis.Extensions;
using CanAtis.Weather.Decoder.ChunkDecoder;
using CanAtis.Weather.Decoder.Entity;

namespace CanAtis.Atis.Nodes;

/// <summary>
/// Represents an ATIS node that provides trend information.
/// </summary>
public class TrendNode : BaseNode<TrendForecast>
{
    /// <inheritdoc/>
    public override void Parse(DecodedMetar metar)
    {
        if (Station == null)
            return;

        var voiceAtis = new List<string>();
        var textAtis = new List<string>();

        var decodedTrend = new DecodedMetar();
        ProcessTrendForecast(metar.TrendForecast, decodedTrend, voiceAtis, textAtis);

        if (metar.TrendForecastFuture != null)
        {
            var futureDecodedTrend = new DecodedMetar();
            ProcessTrendForecast(metar.TrendForecastFuture, futureDecodedTrend, voiceAtis, textAtis, isFuture: true);
        }

        VoiceAtis = string.Join(Station.UseChineseAtis ? "，" : " ", voiceAtis);
        TextAtis = string.Join(Station.UseChineseAtis ? "，" : " ", textAtis);
    }

    /// <inheritdoc/>
    public override string ParseTextVariables(TrendForecast value, string? format)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    public override string ParseVoiceVariables(TrendForecast node, string? format)
    {
        throw new NotImplementedException();
    }

    private static void GetChunkResult(Dictionary<string, object> chunkResult, DecodedMetar decodedMetar)
    {
        if (chunkResult.TryGetValue("Result", out var value) && value is Dictionary<string, object>)
        {
            if (value is Dictionary<string, object> result)
            {
                foreach (var obj in result)
                {
                    typeof(DecodedMetar).GetProperty(obj.Key)?.SetValue(decodedMetar, obj.Value, null);
                }
            }
        }
    }

    private void ProcessTrendForecast(TrendForecast? forecast, DecodedMetar decodedTrend, List<string> voiceAtis,
        List<string> textAtis, bool isFuture = false)
    {
        if (Station == null)
            return;

        if (forecast == null)
        {
            if (!string.IsNullOrEmpty(Station.AtisFormat.Trend.NotAvailableVoice))
            {
                voiceAtis.Add(Station.AtisFormat.Trend.NotAvailableVoice);
            }

            if (!string.IsNullOrEmpty(Station.AtisFormat.Trend.NotAvailableText))
            {
                textAtis.Add(Station.AtisFormat.Trend.NotAvailableText);
            }

            return;
        }

        var useChinese = Station.UseChineseAtis;
        if (!isFuture)
        {
            voiceAtis.Add(useChinese ? "趋势" : "TREND,");
        }

        switch (forecast.ChangeIndicator)
        {
            case TrendForecastType.Becoming:
                voiceAtis.Add(Station.AtisFormat.Trend.BecomingVoice ?? (useChinese ? "逐渐变为" : "BECOMING"));
                textAtis.Add(Station.AtisFormat.Trend.BecomingText ?? (useChinese ? "逐渐变为" : "BECMG"));
                break;
            case TrendForecastType.Temporary:
                voiceAtis.Add(Station.AtisFormat.Trend.TemporaryVoice ?? (useChinese ? "短时" : "TEMPORARY"));
                textAtis.Add(Station.AtisFormat.Trend.TemporaryText ?? (useChinese ? "短时" : "TEMPO"));
                break;
            case TrendForecastType.NoSignificantChanges:
                voiceAtis.Add(Station.AtisFormat.Trend.NosigVoice ?? (useChinese ? "无显著变化" : "NO SIGNIFICANT CHANGES"));
                textAtis.Add(Station.AtisFormat.Trend.NosigText ?? (useChinese ? "无显著变化" : "NOSIG"));
                break;
        }

        if (forecast.AtTime != null)
        {
            if (useChinese)
            {
                voiceAtis.Add($"在{forecast.AtTime.ToChineseSerialFormat()}时");
                textAtis.Add($"在{forecast.AtTime}时");
            }
            else
            {
                if (int.TryParse(forecast.AtTime, out var time))
                {
                    voiceAtis.Add($"AT {time.ToSerialFormat()}.");
                }

                textAtis.Add($"AT{forecast.AtTime}");
            }
        }

        if (forecast.FromTime != null)
        {
            if (useChinese)
            {
                voiceAtis.Add($"从{forecast.FromTime.ToChineseSerialFormat()}时起");
                textAtis.Add($"从{forecast.FromTime}时起");
            }
            else
            {
                if (int.TryParse(forecast.FromTime, out var time))
                {
                    voiceAtis.Add($"FROM {time.ToSerialFormat()}.");
                }

                textAtis.Add($"FM{forecast.FromTime}");
            }
        }

        if (forecast.UntilTime != null)
        {
            if (useChinese)
            {
                voiceAtis.Add($"至{forecast.UntilTime.ToChineseSerialFormat()}时");
                textAtis.Add($"至{forecast.UntilTime}时");
            }
            else
            {
                if (int.TryParse(forecast.UntilTime, out var time))
                {
                    voiceAtis.Add($"UNTIL {time.ToSerialFormat()}.");
                }

                textAtis.Add($"TL{forecast.UntilTime}");
            }
        }

        if (forecast.SurfaceWind != null)
        {
            var chunkResult = new SurfaceWindChunkDecoder().Parse(forecast.SurfaceWind);
            GetChunkResult(chunkResult, decodedTrend);
        }

        if (forecast.PrevailingVisibility != null)
        {
            if (forecast.PrevailingVisibility.Trim() == "CAVOK")
            {
                decodedTrend.Cavok = true;
            }
            else
            {
                var chunk = new VisibilityChunkDecoder();
                var chunkResult = chunk.Parse(forecast.PrevailingVisibility);
                GetChunkResult(chunkResult, decodedTrend);
            }
        }

        if (forecast.WeatherCodes != null)
        {
            var chunk = new PresentWeatherChunkDecoder();
            var chunkResult = chunk.Parse(forecast.WeatherCodes);
            GetChunkResult(chunkResult, decodedTrend);
        }

        if (forecast.Clouds?.Length > 0)
        {
            var chunk = new CloudChunkDecoder();
            var chunkResult = chunk.Parse(forecast.Clouds);
            GetChunkResult(chunkResult, decodedTrend);
        }

        if (decodedTrend.SurfaceWind != null)
        {
            var node = NodeParser.Parse<SurfaceWindNode, SurfaceWind>(decodedTrend, Station);
            voiceAtis.Add(node.VoiceAtis);
            textAtis.Add(node.TextAtis);
        }

        if (decodedTrend.Cavok)
        {
            voiceAtis.Add(Station.AtisFormat.Visibility.CavokVoice);
            textAtis.Add(Station.AtisFormat.Visibility.CavokText);
        }
        else if (decodedTrend.Visibility != null)
        {
            var node = NodeParser.Parse<PrevailingVisibilityNode, Visibility>(decodedTrend, Station);
            voiceAtis.Add(node.VoiceAtis);
            textAtis.Add(node.TextAtis);
        }

        if (decodedTrend.PresentWeather.Count > 0)
        {
            foreach (var weatherType in decodedTrend.PresentWeather)
            {
                if (string.IsNullOrEmpty(weatherType.RawValue))
                    continue;

                if (Station.AtisFormat.PresentWeather.PresentWeatherTypes.TryGetValue(weatherType.RawValue.Trim(), out var type))
                {
                    voiceAtis.Add(type.Spoken);
                    textAtis.Add(type.Text);
                }
            }
        }

        if (decodedTrend.Clouds.Count > 0)
        {
            var node = NodeParser.Parse<CloudNode, CloudLayer>(decodedTrend, Station);
            voiceAtis.Add(node.VoiceAtis);
            textAtis.Add(node.TextAtis);
        }
    }
}
