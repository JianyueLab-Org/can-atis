// <copyright file="ChineseAtisFormat.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using CanAtis.Profiles.AtisFormat.Nodes;
using CanAtis.Profiles.Models;
using CanAtis.TextToSpeech;

namespace CanAtis.Profiles.AtisFormat;

/// <summary>
/// Provides standard Chinese ATIS formatting defaults (MH/T 4034-2012 &amp; MH/T 4014) and helpers.
/// </summary>
public static class ChineseAtisFormat
{
    /// <summary>
    /// The default preset template for Chinese ATIS stations following MH/T 4034-2012 section 5.1.4 order.
    /// </summary>
    public const string DefaultPresetTemplate =
        "[FACILITY]情报通播[ATIS_CODE]，[TIME]。[ARPT_COND]。[WX]。[TL]。[NOTAMS]。";

    private static readonly Dictionary<string, string> s_phenomena = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DZ"] = "毛毛雨",
        ["RA"] = "雨",
        ["SN"] = "雪",
        ["SG"] = "米雪",
        ["IC"] = "冰晶",
        ["PL"] = "冰粒",
        ["GR"] = "冰雹",
        ["GS"] = "小冰雹",
        ["UP"] = "未知降水",
        ["BR"] = "轻雾",
        ["FG"] = "雾",
        ["FU"] = "烟",
        ["VA"] = "火山灰",
        ["DU"] = "浮尘",
        ["SA"] = "扬沙",
        ["HZ"] = "霾",
        ["PO"] = "尘卷风",
        ["SQ"] = "飑",
        ["FC"] = "漏斗云",
        ["SS"] = "沙暴",
        ["DS"] = "尘暴",
    };

    /// <summary>
    /// Creates an <see cref="AtisFormat"/> populated with Chinese ATIS defaults.
    /// </summary>
    /// <returns>A Chinese <see cref="AtisFormat"/> instance.</returns>
    public static AtisFormat Create()
    {
        var format = new AtisFormat();

        format.ObservationTime.Template = new Template
        {
            Text = "{time}UTC{special}",
            Voice = "{time}UTC{special}",
        };

        format.SurfaceWind.SpeakLeadingZero = true;
        format.SurfaceWind.SpeakWindSpeedGroupFormat = false;
        format.SurfaceWind.Standard.Template = new Template
        {
            Text = "风向{wind_dir}度，风速{wind_spd}{wind_unit}",
            Voice = "风向{wind_dir}度，风速{wind_spd}{wind_unit}",
        };
        format.SurfaceWind.StandardGust.Template = new Template
        {
            Text = "风向{wind_dir}度，风速{wind_spd}{wind_unit}，阵风{wind_gust}{wind_unit}",
            Voice = "风向{wind_dir}度，风速{wind_spd}{wind_unit}，阵风{wind_gust}{wind_unit}",
        };
        format.SurfaceWind.Variable.Template = new Template
        {
            Text = "风向不定，风速{wind_spd}{wind_unit}",
            Voice = "风向不定，风速{wind_spd}{wind_unit}",
        };
        format.SurfaceWind.VariableGust.Template = new Template
        {
            Text = "风向不定，风速{wind_spd}{wind_unit}，阵风{wind_gust}{wind_unit}",
            Voice = "风向不定，风速{wind_spd}{wind_unit}，阵风{wind_gust}{wind_unit}",
        };
        format.SurfaceWind.VariableDirection.Template = new Template
        {
            Text = "风向变化{wind_vmin}度到{wind_vmax}度",
            Voice = "风向变化{wind_vmin}度到{wind_vmax}度",
        };
        format.SurfaceWind.Calm.CalmWindSpeed = 0;
        format.SurfaceWind.Calm.Template = new Template
        {
            Text = "静风",
            Voice = "静风",
        };

        format.Visibility.Template = new Template
        {
            Text = "能见度{visibility}",
            Voice = "能见度{visibility}",
        };
        format.Visibility.CavokText = "CAVOK";
        format.Visibility.CavokVoice = "CAV OK";
        format.Visibility.UnlimitedVisibilityText = "能见度10公里以上";
        format.Visibility.UnlimitedVisibilityVoice = "能见度十公里以上";
        format.Visibility.IncludeVisibilitySuffix = true;
        format.Visibility.MetersCutoff = 5000;
        format.Visibility.MetersUnitVoice = "米";
        format.Visibility.KilometersUnitVoice = "公里";
        format.Visibility.North = "北面";
        format.Visibility.NorthEast = "东北面";
        format.Visibility.East = "东面";
        format.Visibility.SouthEast = "东南面";
        format.Visibility.South = "南面";
        format.Visibility.SouthWest = "西南面";
        format.Visibility.West = "西面";
        format.Visibility.NorthWest = "西北面";
        format.Visibility.DirectionText = new Dictionary<string, string>
        {
            ["N"] = "北",
            ["NE"] = "东北",
            ["E"] = "东",
            ["SE"] = "东南",
            ["S"] = "南",
            ["SW"] = "西南",
            ["W"] = "西",
            ["NW"] = "西北",
        };

        format.RunwayVisualRange.SpokenText = "跑道视程";
        format.RunwayVisualRange.NeutralTendency = "无明显变化";
        format.RunwayVisualRange.GoingUpTendency = "呈上升趋势";
        format.RunwayVisualRange.GoingDownTendency = "呈下降趋势";
        format.RunwayVisualRange.TendencyText = new Dictionary<string, string>
        {
            ["N"] = "无变化",
            ["U"] = "上升",
            ["D"] = "下降",
        };
        format.RunwayVisualRange.VoicePhrases = new Dictionary<string, string>
        {
            ["Less than"] = "小于{value}米",
            ["More than"] = "大于{value}米",
            ["Variable"] = "变化于{min}米到{max}米",
            ["Variable, less than"] = "变化于小于{min}米到{max}米",
            ["Variable to greater than"] = "变化于{min}米到大于{max}米",
            ["Variable, less than to greater than"] = "变化于小于{min}米到大于{max}米",
        };

        format.PresentWeather.Template = new Template { Text = "{weather}", Voice = "{weather}" };
        foreach (var key in format.PresentWeather.PresentWeatherTypes.Keys.ToList())
        {
            var translated = TranslateWeatherCode(key);
            format.PresentWeather.PresentWeatherTypes[key] =
                new PresentWeather.WeatherDescriptorType(translated, translated);
        }

        format.RecentWeather.Template = new Template
        {
            Text = "近时天气{weather}",
            Voice = "近时天气{weather}",
        };

        format.Clouds.IdentifyCeilingLayer = false;
        format.Clouds.IdentifyCeilingLayerTextAtis = false;
        format.Clouds.TextAtisCeilingPrefix = "云幕";
        format.Clouds.ConvertToMetric = true;
        format.Clouds.UndeterminedLayerAltitude = new UndeterminedLayer("未测", "无法测定");
        format.Clouds.UndeterminedVerticalVisibility = new UndeterminedLayer("未测", "无法测定");
        format.Clouds.AutomaticCbDetection = new AutomaticCbDetection("探测到积雨云", "探测到积雨云");
        format.Clouds.Types = new Dictionary<string, CloudType>
        {
            ["FEW"] = new("少云{altitude:1}米", "少云，云底高{altitude}"),
            ["SCT"] = new("疏云{altitude:1}米{convective}", "疏云，云底高{altitude}{convective}"),
            ["BKN"] = new("多云{altitude:1}米{convective}", "多云，云底高{altitude}{convective}"),
            ["OVC"] = new("满天云{altitude:1}米{convective}", "满天云，云底高{altitude}{convective}"),
            ["VV"] = new("垂直能见度{altitude:1}米", "垂直能见度{altitude}"),
            ["NSC"] = new("无重要云", "无重要云"),
            ["NCD"] = new("未探测到云", "未探测到云"),
            ["CLR"] = new("晴空", "晴空"),
            ["SKC"] = new("碧空", "碧空"),
            ["UND"] = new("{amount}云高未测{convective}", "{amount}，云高无法测定{convective}"),
        };
        format.Clouds.ConvectiveTypes = new Dictionary<string, string>
        {
            ["CB"] = "积雨云",
            ["TCU"] = "浓积云",
        };
        format.Clouds.ConvectiveTypesText = new Dictionary<string, string>
        {
            ["CB"] = "积雨云",
            ["TCU"] = "浓积云",
        };

        format.Temperature.SpeakLeadingZero = true;
        format.Temperature.Template = new Template
        {
            Text = "气温{temp:##-}摄氏度",
            Voice = "气温{temp}摄氏度",
        };

        format.Dewpoint.SpeakLeadingZero = true;
        format.Dewpoint.Template = new Template
        {
            Text = "露点{dewpoint:##-}摄氏度",
            Voice = "露点{dewpoint}摄氏度",
        };

        format.Altimeter.Template = new Template
        {
            Text = "修正海压{altimeter|hpa}百帕",
            Voice = "修正海压{altimeter|hpa}百帕",
        };

        format.Trend.NosigText = "无显著变化";
        format.Trend.NosigVoice = "无显著变化";
        format.Trend.BecomingText = "逐渐变为";
        format.Trend.BecomingVoice = "逐渐变为";
        format.Trend.TemporaryText = "短时";
        format.Trend.TemporaryVoice = "短时";

        format.WindShear.AllRunwayText = "所有跑道风切变";
        format.WindShear.AllRunwayVoice = "所有跑道有风切变";
        format.WindShear.RunwayText = "跑道{Runway}风切变";
        format.WindShear.RunwayVoice = "跑道{Runway}有风切变";

        format.RunwayCondition.TextTemplate = "跑道{runway}{deposit}{depth}{friction}";
        format.RunwayCondition.VoiceTemplate = "跑道{runway}{deposit}{depth}{friction}";
        format.RunwayCondition.Terms = new Dictionary<string, RunwayConditionTerm>
        {
            ["ClearAndDry"] = new("干洁", "干洁"),
            ["Damp"] = new("潮湿", "潮湿"),
            ["Wet"] = new("湿", "湿"),
            ["Rime"] = new("有霜", "有霜"),
            ["DrySnow"] = new("覆盖干雪", "覆盖干雪"),
            ["WetSnow"] = new("覆盖湿雪", "覆盖湿雪"),
            ["Slush"] = new("覆盖雪浆", "覆盖雪浆"),
            ["Ice"] = new("结冰", "结冰"),
            ["CompactedSnow"] = new("覆盖压实雪", "覆盖压实雪"),
            ["FrozenRuts"] = new("有冻结车辙", "有冻结车辙"),
            ["NotOperational"] = new("因道面积物不可用", "因道面积物不可用"),
            ["DepthMillimeter"] = new("厚度{value}毫米", "厚度{value}毫米"),
            ["DepthMillimeters"] = new("厚度{value}毫米", "厚度{value}毫米"),
            ["DepthCentimeters"] = new("厚度{value}厘米", "厚度{value}厘米"),
            ["FrictionGood"] = new("摩擦系数好", "预计表面摩擦系数好"),
            ["FrictionMediumToGood"] = new("摩擦系数中到好", "预计表面摩擦系数中到好"),
            ["FrictionMedium"] = new("摩擦系数中", "预计表面摩擦系数中"),
            ["FrictionMediumToPoor"] = new("摩擦系数中到差", "预计表面摩擦系数中到差"),
            ["FrictionPoor"] = new("摩擦系数差", "预计表面摩擦系数差"),
            ["FrictionUnreliable"] = new("摩擦系数不可靠", "预计表面摩擦系数不可靠"),
        };

        format.RemarkWind.TextTemplate = "{height}英尺风向{dir}度，风速{speed}";
        format.RemarkWind.VoiceTemplate = "{height}英尺风向{dir}度，风速{speed}";

        format.AutoObservation.TextTemplate = "自动观测";
        format.AutoObservation.VoiceTemplate = "自动观测";

        format.TransitionLevel.Template = new Template
        {
            Text = "过渡高度层{trl}米",
            Voice = "过渡高度层{trl|text}米",
        };

        format.Notams.Template = new Template
        {
            Text = "{notams}",
            Voice = "{notams}",
        };

        format.ClosingStatement.Template = new Template
        {
            Text = "首次与管制员联络时报告您已收到通播{letter}。",
            Voice = "首次与管制员联络时报告您已收到通播{letter|word}。",
        };

        return format;
    }

    /// <summary>
    /// Configures an <see cref="AtisStation"/> for Chinese ATIS with standard Chinese formatting defaults.
    /// </summary>
    /// <param name="station">The station to configure.</param>
    public static void ApplyTo(AtisStation station)
    {
        station.UseChineseAtis = true;
        station.AtisFormat = Create();
        station.AirportConditionsSeparator = "。";
        station.NotamsSeparator = "。";
    }

    /// <summary>
    /// Resets an <see cref="AtisStation"/> back to default English ATIS formatting.
    /// </summary>
    /// <param name="station">The station to reset.</param>
    public static void ResetToEnglish(AtisStation station)
    {
        station.UseChineseAtis = false;
        station.AtisFormat = new AtisFormat();
        station.AirportConditionsSeparator = ". ";
        station.NotamsSeparator = ". ";
    }

    /// <summary>
    /// Backs up the station's current formatting and separators into <see cref="AtisStation.PreviousLanguageFormat"/>,
    /// then restores a saved snapshot matching <paramref name="useChinese"/> or applies that language's defaults.
    /// </summary>
    /// <param name="station">The station to update.</param>
    /// <param name="useChinese">Whether bilingual Chinese formatting should be active.</param>
    public static void SwitchLanguageFormat(AtisStation station, bool useChinese)
    {
        var backup = new LanguageFormatSnapshot
        {
            UseChineseAtis = !useChinese,
            AtisFormat = station.AtisFormat,
            AirportConditionsSeparator = station.AirportConditionsSeparator,
            NotamsSeparator = station.NotamsSeparator,
        };
        var restore = station.PreviousLanguageFormat is { } saved && saved.UseChineseAtis == useChinese
            ? saved
            : null;
        station.PreviousLanguageFormat = backup;

        if (restore != null)
        {
            station.UseChineseAtis = useChinese;
            station.AtisFormat = restore.AtisFormat;
            station.AirportConditionsSeparator = restore.AirportConditionsSeparator;
            station.NotamsSeparator = restore.NotamsSeparator;
        }
        else if (useChinese)
        {
            ApplyTo(station);
        }
        else
        {
            ResetToEnglish(station);
        }
    }

    /// <summary>
    /// Determines whether a Windows SAPI voice name or identifier refers to an explicit Chinese voice.
    /// </summary>
    /// <param name="voiceName">The voice display name or identifier.</param>
    /// <returns><c>true</c> if the voice matches a known Chinese Windows SAPI voice; otherwise <c>false</c>.</returns>
    public static bool IsChineseWindowsVoice(string? voiceName) =>
        TextToSpeechService.IsWindowsVoiceName(voiceName) &&
        !string.Equals(voiceName, TextToSpeechService.WindowsDefaultVoiceName, StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(voiceName, TextToSpeechService.WindowsDefaultVoiceId, StringComparison.OrdinalIgnoreCase) &&
        (voiceName!.Contains("Chinese", StringComparison.OrdinalIgnoreCase) ||
         voiceName.Contains("中文", StringComparison.OrdinalIgnoreCase) ||
         voiceName.Contains("Huihui", StringComparison.OrdinalIgnoreCase) ||
         voiceName.Contains("Yaoyao", StringComparison.OrdinalIgnoreCase) ||
         voiceName.Contains("Kangkang", StringComparison.OrdinalIgnoreCase) ||
         voiceName.Contains("Xiaoxiao", StringComparison.OrdinalIgnoreCase) ||
         voiceName.Contains("Yunxi", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Finds an explicit local Windows Chinese voice from the available TTS voice list, if one is installed.
    /// </summary>
    /// <param name="voices">The available TTS voices.</param>
    /// <returns>The Chinese Windows voice display name, or <c>null</c> if none is installed.</returns>
    public static string? FindPreferredChineseVoice(IEnumerable<VoiceMetaData>? voices) =>
        voices?.FirstOrDefault(v =>
            v.Id.StartsWith(TextToSpeechService.WindowsVoiceIdPrefix, StringComparison.OrdinalIgnoreCase) &&
            IsChineseWindowsVoice(v.Name))?.Name;

    /// <summary>
    /// Creates an ICAO English <see cref="AtisFormat"/> used for the English half of a bilingual Chinese/English ATIS,
    /// preserving station-specific operational settings (transition levels, magnetic variation, routine obs times).
    /// </summary>
    /// <param name="source">The station's configured ATIS format.</param>
    /// <returns>An ICAO English <see cref="AtisFormat"/> instance.</returns>
    public static AtisFormat CreateCompanionEnglishFormat(AtisFormat source)
    {
        var format = new AtisFormat();

        format.ObservationTime.StandardUpdateTime = source.ObservationTime.StandardUpdateTime?.ToList();
        format.ObservationTime.Template = new Template
        {
            Text = "{time}Z",
            Voice = "{time} ZULU {special}",
        };

        format.SurfaceWind.SpeakLeadingZero = true;
        format.SurfaceWind.MagneticVariation = new MagneticVariationMeta
        {
            Enabled = source.SurfaceWind.MagneticVariation.Enabled,
            MagneticDegrees = source.SurfaceWind.MagneticVariation.MagneticDegrees,
        };
        format.SurfaceWind.Standard.Template = new Template
        {
            Text = "{wind_dir}{wind_spd}{wind_unit}",
            Voice = "WIND {wind_dir} DEGREES {wind_spd} {wind_unit}",
        };
        format.SurfaceWind.StandardGust.Template = new Template
        {
            Text = "{wind_dir}{wind_spd}G{wind_gust}{wind_unit}",
            Voice = "WIND {wind_dir} DEGREES {wind_spd} {wind_unit} GUSTING {wind_gust} {wind_unit}",
        };
        format.SurfaceWind.Variable.Template = new Template
        {
            Text = "VRB{wind_spd}{wind_unit}",
            Voice = "WIND VARIABLE {wind_spd} {wind_unit}",
        };
        format.SurfaceWind.VariableGust.Template = new Template
        {
            Text = "VRB{wind_spd}G{wind_gust}{wind_unit}",
            Voice = "WIND VARIABLE {wind_spd} {wind_unit} GUSTING {wind_gust} {wind_unit}",
        };
        format.SurfaceWind.VariableDirection.Template = new Template
        {
            Text = "{wind_vmin}V{wind_vmax}",
            Voice = "WIND VARIABLE BETWEEN {wind_vmin} AND {wind_vmax} DEGREES",
        };
        format.SurfaceWind.Calm.CalmWindSpeed = 0;
        format.SurfaceWind.Calm.Template = new Template
        {
            Text = "{wind}",
            Voice = "WIND CALM",
        };

        format.Clouds.ConvertToMetric = source.Clouds.ConvertToMetric;
        format.Clouds.IdentifyCeilingLayer = false;

        format.Temperature.SpeakLeadingZero = true;
        format.Dewpoint.SpeakLeadingZero = true;

        format.Visibility.CavokVoice = "CAV OK";

        format.Altimeter.Template = new Template
        {
            Text = "Q{altimeter|hpa}",
            Voice = "QNH {altimeter|hpa}",
        };

        format.TransitionLevel.Values = source.TransitionLevel.Values
            .Select(v => new TransitionLevelMeta(v.Low, v.High, v.Altitude))
            .ToList();
        format.TransitionLevel.Template = new Template
        {
            Text = "TL {trl}",
            Voice = "TRANSITION LEVEL {trl|text}",
        };

        format.Notams.Template = new Template
        {
            Text = "{notams}",
            Voice = "{notams}",
        };

        format.ClosingStatement.AutoIncludeClosingStatement = source.ClosingStatement.AutoIncludeClosingStatement;
        format.ClosingStatement.Template = new Template
        {
            Text = "ADVS YOU HAVE INFO {letter}.",
            Voice = "ADVISE ON INITIAL CONTACT, YOU HAVE INFORMATION {letter|word}.",
        };

        return format;
    }

    /// <summary>
    /// Builds the default ICAO English template for the English half of a bilingual ATIS.
    /// </summary>
    /// <param name="atisType">The station ATIS type.</param>
    /// <param name="includeClosing">Whether to include the closing statement placeholder.</param>
    /// <returns>The English preset template.</returns>
    public static string GetCompanionEnglishTemplate(AtisType atisType, bool includeClosing)
    {
        var typeWord = atisType switch
        {
            AtisType.Arrival => "ARRIVAL ",
            AtisType.Departure => "DEPARTURE ",
            _ => string.Empty,
        };
        var closing = includeClosing ? " [CLOSING]" : string.Empty;
        return $"[FACILITY] {typeWord}INFORMATION [ATIS_CODE], [TIME]. [ARPT_COND] [WX] [TL] [NOTAMS]{closing}";
    }

    /// <summary>
    /// Finds a local Windows English voice from the available TTS voice list, if one is installed.
    /// </summary>
    /// <param name="voices">The available TTS voices.</param>
    /// <returns>The English Windows voice display name, or <c>null</c> if none is found.</returns>
    public static string? FindPreferredEnglishWindowsVoice(IEnumerable<VoiceMetaData>? voices)
    {
        if (voices == null)
            return null;

        var windowsVoices = voices
            .Where(v => v.Id.StartsWith(TextToSpeechService.WindowsVoiceIdPrefix, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(v.Id, TextToSpeechService.WindowsDefaultVoiceId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return windowsVoices.FirstOrDefault(v =>
            v.Name.Contains("English", StringComparison.OrdinalIgnoreCase) ||
            v.Name.Contains("Zira", StringComparison.OrdinalIgnoreCase) ||
            v.Name.Contains("David", StringComparison.OrdinalIgnoreCase) ||
            v.Name.Contains("Mark", StringComparison.OrdinalIgnoreCase) ||
            v.Name.Contains("George", StringComparison.OrdinalIgnoreCase) ||
            v.Name.Contains("Hazel", StringComparison.OrdinalIgnoreCase))?.Name;
    }

    /// <summary>
    /// Translates a METAR present weather code (e.g. "+TSRA", "-RA", "BCFG", "VCSH") into standard Chinese.
    /// </summary>
    /// <param name="code">The METAR weather code.</param>
    /// <returns>The Chinese meteorological description.</returns>
    public static string TranslateWeatherCode(string code)
    {
        var remaining = code.Trim().ToUpperInvariant();
        if (remaining == "NSW")
            return "无重要天气";

        var prefix = string.Empty;
        var suffix = string.Empty;

        if (remaining.StartsWith('+'))
        {
            prefix = remaining == "+FC" ? "强" : "强";
            remaining = remaining[1..];
        }
        else if (remaining.StartsWith('-'))
        {
            prefix = "小";
            remaining = remaining[1..];
        }
        else if (remaining.StartsWith("VC", StringComparison.Ordinal))
        {
            prefix = "本场附近有";
            remaining = remaining[2..];
        }

        var descriptor = string.Empty;
        if (remaining.Length >= 2)
        {
            var head = remaining[..2];
            switch (head)
            {
                case "MI":
                    descriptor = "浅";
                    remaining = remaining[2..];
                    break;
                case "BC":
                    descriptor = "片状";
                    remaining = remaining[2..];
                    break;
                case "PR":
                    descriptor = "部分";
                    remaining = remaining[2..];
                    break;
                case "DR":
                    descriptor = "低吹";
                    remaining = remaining[2..];
                    break;
                case "BL":
                    descriptor = "高吹";
                    remaining = remaining[2..];
                    break;
                case "SH":
                    descriptor = "阵性";
                    remaining = remaining[2..];
                    break;
                case "TS":
                    descriptor = remaining.Length > 2 ? "雷暴伴" : "雷暴";
                    remaining = remaining[2..];
                    break;
                case "FZ":
                    descriptor = "冻";
                    remaining = remaining[2..];
                    break;
            }
        }

        // Handle common concise Chinese terms like 小阵雨 / 强雷暴伴雨 / 冻雨
        if (descriptor == "阵性" && remaining == "RA")
            return $"{prefix}阵雨";
        if (descriptor == "阵性" && remaining == "SN")
            return $"{prefix}阵雪";
        if (descriptor == "阵性" && remaining.Length == 0)
            return $"{prefix}阵性降水";
        if (prefix == "小" && remaining is "DS" or "SS")
            prefix = "轻";
        if (prefix == "强" && remaining is "RA" or "SN" or "DZ")
            prefix = "大";

        var parts = new List<string>();
        while (remaining.Length >= 2)
        {
            var token = remaining[..2];
            if (s_phenomena.TryGetValue(token, out var zh))
            {
                parts.Add(zh);
                remaining = remaining[2..];
            }
            else
            {
                break;
            }
        }

        var body = string.Join("夹", parts);
        if (descriptor == "雷暴伴" && prefix is "大" or "强" or "小" or "轻")
            return $"雷暴伴{prefix}{body}{suffix}";

        var combined = $"{prefix}{descriptor}{body}{suffix}";
        return string.IsNullOrEmpty(combined) ? code : combined;
    }
}

/// <summary>
/// Captures a station's formatting rules and static-definition separators for restoring after switching bilingual mode.
/// </summary>
public class LanguageFormatSnapshot
{
    /// <summary>Gets or sets whether this snapshot belongs to bilingual Chinese mode.</summary>
    public bool UseChineseAtis { get; set; }

    /// <summary>Gets or sets the saved ATIS format configuration.</summary>
    public AtisFormat AtisFormat { get; set; } = new();

    /// <summary>Gets or sets the saved static airport conditions separator.</summary>
    public string AirportConditionsSeparator { get; set; } = ". ";

    /// <summary>Gets or sets the saved static NOTAMs separator.</summary>
    public string NotamsSeparator { get; set; } = ". ";

    /// <summary>Creates a copy of this snapshot.</summary>
    /// <returns>A cloned snapshot instance.</returns>
    public LanguageFormatSnapshot Clone() => new()
    {
        UseChineseAtis = UseChineseAtis,
        AtisFormat = AtisFormat.Clone(),
        AirportConditionsSeparator = AirportConditionsSeparator,
        NotamsSeparator = NotamsSeparator,
    };
}
