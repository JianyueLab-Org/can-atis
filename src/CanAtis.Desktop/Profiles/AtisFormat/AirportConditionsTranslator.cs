// <copyright file="AirportConditionsTranslator.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CanAtis.Profiles.AtisFormat;

/// <summary>
/// Provides offline bidirectional translation between Chinese and English ATIS airport conditions
/// following CAAC MH/T 4034-2012 and MH/T 4014 radiotelephony phraseology.
/// </summary>
public static partial class AirportConditionsTranslator
{
    private const string RwyToken = @"\^?(?:0?[1-9]|[1-2][0-9]|3[0-6])[LRC]?";
    private const string RwyList = @"\^?(?:0?[1-9]|[1-2][0-9]|3[0-6])[LRC]?(?:\s*(?:,|，|/|、|和|及|AND)\s*\^?(?:0?[1-9]|[1-2][0-9]|3[0-6])[LRC]?)*";
    private const string TwyToken = @"\*?[A-Za-z]{1,2}\d{0,2}";
    private const string AltToken = @"\{?\d+\}?";

    private static readonly (string Zh, string En)[] s_exactPhrases =
    [
        ("如果需要全跑道起飞，请在申请放行许可时向管制员申请", "IF YOU NEED FULL LENGTH RUNWAY FOR DEPARTURE ADVISE CONTROLLER WHEN REQUEST ATC CLEARANCE"),
        ("地面滑行时请把应答机设置在S模式", "PLEASE SET TRANSPONDER ON MODE *S WHILE TAXIING"),
        ("地面滑行时请将应答机设置在S模式", "PLEASE SET TRANSPONDER ON MODE *S WHILE TAXIING"),
        ("跑道独立平行离场", "RUNWAY INDEPENDENT PARALLEL DEPARTURES"),
        ("独立平行离场", "INDEPENDENT PARALLEL DEPARTURES"),
        ("独立平行仪表进近", "INDEPENDENT PARALLEL INSTRUMENT APPROACHES"),
        ("独立平行进近", "INDEPENDENT PARALLEL APPROACHES"),
        ("相关平行仪表进近", "DEPENDENT PARALLEL INSTRUMENT APPROACHES"),
        ("注意相关平行进近", "CAUTION DEPENDENT PARALLEL APPROACHES"),
        ("相关平行进近", "DEPENDENT PARALLEL APPROACHES"),
        ("目视进近正在实施", "VISUAL APPROACH IN PROGRESS"),
        ("隔离平行运行", "SEGREGATED PARALLEL OPERATIONS"),
        ("半混合运行", "SEMI-MIXED OPERATIONS"),
        ("同时平行进近", "SIMULTANEOUS PARALLEL APPROACHES"),
        ("同时仪表进近", "SIMULTANEOUS INSTRUMENT APPROACHES"),
        ("同时离场", "SIMULTANEOUS DEPARTURES"),
        ("双跑道运行", "DUAL RUNWAY OPERATIONS"),
        ("三跑道运行", "TRIPLE RUNWAY OPERATIONS"),
        ("实施低能见度运行程序", "LOW VISIBILITY PROCEDURES IN FORCE"),
        ("低能见度运行", "LOW VISIBILITY PROCEDURES IN FORCE"),
        ("二类仪表进近运行", "CAT II OPERATIONS IN PROGRESS"),
        ("二类运行", "CAT II OPERATIONS IN PROGRESS"),
        ("三类仪表进近运行", "CAT III OPERATIONS IN PROGRESS"),
        ("三类运行", "CAT III OPERATIONS IN PROGRESS"),
        ("机场附近有鸟群活动", "BIRD ACTIVITY IN VICINITY OF AIRPORT"),
        ("本场附近有鸟群活动", "BIRD ACTIVITY IN VICINITY OF AIRPORT"),
        ("注意鸟群活动", "CAUTION BIRD ACTIVITY"),
        ("鸟群活动", "BIRD ACTIVITY"),
        ("进近和起飞航道有风切变", "WIND SHEAR REPORTED ON APPROACH AND DEPARTURE"),
        ("注意风切变", "CAUTION WIND SHEAR"),
        ("本场RNAV离场可用", "RNAV DEPARTURE AVAILABLE"),
        ("RNAV离场可用", "RNAV DEPARTURE AVAILABLE"),
        ("本场RNAV进场可用", "RNAV ARRIVAL AVAILABLE"),
        ("RNAV进场可用", "RNAV ARRIVAL AVAILABLE"),
        ("刹车效应中到好", "BRAKING ACTION MEDIUM TO GOOD"),
        ("刹车效应中到差", "BRAKING ACTION MEDIUM TO POOR"),
        ("刹车效应不可靠", "BRAKING ACTION UNRELIABLE"),
        ("刹车效应好", "BRAKING ACTION GOOD"),
        ("刹车效应中", "BRAKING ACTION MEDIUM"),
        ("刹车效应差", "BRAKING ACTION POOR"),
        ("预期雷达引导", "EXPECT RADAR VECTORS"),
        ("雷达引导", "RADAR VECTORS"),
    ];

    private static readonly (string Zh, string En)[] s_approachTypes =
    [
        ("ILS/DME", "ILS DME"),
        ("VOR/DME", "VOR DME"),
        ("盲降", "ILS"),
        ("ILS", "ILS"),
        ("RNP", "RNP"),
        ("RNAV", "RNAV"),
        ("VOR", "VOR"),
        ("NDB", "NDB"),
        ("目视", "VISUAL"),
        ("仪表", "INSTRUMENT"),
    ];

    private static readonly (string Zh, string En)[] s_surfaceStates =
    [
        ("干洁", "DRY"),
        ("潮湿", "DAMP"),
        ("积雪", "SNOW COVERED"),
        ("结冰", "ICY"),
        ("湿", "WET"),
        ("干", "DRY"),
    ];

    /// <summary>
    /// Translates Chinese airport conditions into standard ICAO/CAAC English ATIS phraseology.
    /// Unrecognized clauses are preserved as-is so manual text is never lost.
    /// </summary>
    /// <param name="chinese">The Chinese airport conditions text.</param>
    /// <returns>The translated English airport conditions text.</returns>
    public static string TranslateToEnglish(string? chinese)
    {
        if (string.IsNullOrWhiteSpace(chinese))
            return string.Empty;

        var sentences = SplitSentences(chinese, isChinese: true);
        var translatedSentences = new List<string>(sentences.Count);

        foreach (var sentence in sentences)
        {
            var trimmedSentence = sentence.Trim();
            if (trimmedSentence.Length == 0)
                continue;

            // Match multi-clause full sentences first (e.g., sentences containing an internal Chinese comma).
            var fullMatch = TryTranslateExactZhToEn(trimmedSentence);
            if (fullMatch != null)
            {
                translatedSentences.Add(fullMatch + ".");
                continue;
            }

            // Keep commas inside runway lists (e.g. "跑道18L，18R关闭") attached to the same clause.
            var clauses = Regex.Split(trimmedSentence,
                $@"(?<!(?<![0-9A-Za-z.]){RwyToken}\s*)[,，]|[,，](?!\s*{RwyToken}\s*(?:[,，/、和及]|AND|用于|关闭|干|潮湿|湿|积雪|结冰|使用中?$|预期|预计|$))",
                RegexOptions.IgnoreCase);
            var translatedClauses = new List<string>(clauses.Length);
            foreach (var clause in clauses)
            {
                var translated = TranslateClauseZhToEn(clause.Trim());
                if (!string.IsNullOrWhiteSpace(translated))
                {
                    translatedClauses.Add(translated);
                }
            }

            if (translatedClauses.Count > 0)
            {
                var joined = string.Join(", ", translatedClauses).TrimEnd('.', '。');
                translatedSentences.Add(joined + ".");
            }
        }

        return string.Join(" ", translatedSentences);
    }

    /// <summary>
    /// Translates English airport conditions into standard CAAC Chinese ATIS phraseology (MH/T 4014).
    /// Unrecognized clauses are preserved as-is so manual text is never lost.
    /// </summary>
    /// <param name="english">The English airport conditions text.</param>
    /// <returns>The translated Chinese airport conditions text.</returns>
    public static string TranslateToChinese(string? english)
    {
        if (string.IsNullOrWhiteSpace(english))
            return string.Empty;

        var sentences = SplitSentences(english, isChinese: false);
        var translatedSentences = new List<string>(sentences.Count);

        foreach (var sentence in sentences)
        {
            var trimmedSentence = sentence.Trim();
            if (trimmedSentence.Length == 0)
                continue;

            var fullMatch = TryTranslateExactEnToZh(trimmedSentence);
            if (fullMatch != null)
            {
                translatedSentences.Add(fullMatch + "。");
                continue;
            }

            // Keep commas inside English multi-runway lists (e.g. "18R, 18L AND 19") attached to the same clause.
            var clauses = Regex.Split(trimmedSentence, $@"[,，](?!\s*{RwyToken}\s*(?:,|AND\b))", RegexOptions.IgnoreCase);
            var translatedClauses = new List<string>(clauses.Length);
            foreach (var clause in clauses)
            {
                var translated = TranslateClauseEnToZh(clause.Trim());
                if (!string.IsNullOrWhiteSpace(translated))
                {
                    translatedClauses.Add(translated);
                }
            }

            if (translatedClauses.Count > 0)
            {
                var joined = string.Join("，", translatedClauses).TrimEnd('。', '.');
                translatedSentences.Add(joined + "。");
            }
        }

        return string.Concat(translatedSentences);
    }

    private static List<string> SplitSentences(string text, bool isChinese)
    {
        // Avoid splitting on decimal points in frequencies (e.g. 121.6), while still splitting on "121.6. NEXT".
        var pattern = isChinese ? @"[。；;\r\n]+|\.(?!\d)" : @"[；;\r\n]+|\.(?!\d)|。";
        return Regex.Split(text.Trim(), pattern)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();
    }

    private static string? TryTranslateExactZhToEn(string text)
    {
        var normalized = text.Trim().TrimEnd('。', '.', '，', ',');
        foreach (var (zh, en) in s_exactPhrases)
        {
            if (string.Equals(normalized, zh, StringComparison.OrdinalIgnoreCase))
                return en;
        }

        return null;
    }

    private static string? TryTranslateExactEnToZh(string text)
    {
        var normalized = NormalizeSpaces(text.Trim().TrimEnd('.', '。', ',', '，'));
        foreach (var (zh, en) in s_exactPhrases)
        {
            if (string.Equals(normalized, en, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(normalized, en.Replace("*", ""), StringComparison.OrdinalIgnoreCase))
            {
                return zh;
            }
        }

        return null;
    }

    private static string TranslateClauseZhToEn(string clause)
    {
        if (string.IsNullOrWhiteSpace(clause))
            return string.Empty;

        var exact = TryTranslateExactZhToEn(clause);
        if (exact != null)
            return exact;

        Match m;

        // 跑道36L起始高度{1200}[米] / 36L跑道起始高度1200米
        m = Regex.Match(clause, $@"^(?:跑道\s*(?<rwy>{RwyToken})|(?<rwy>{RwyToken})\s*跑道)\s*(?:起始高度|初始高度|初始爬升高度)\s*(?<alt>{AltToken})\s*米?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var rwy = CleanRunway(m.Groups["rwy"].Value);
            var alt = WrapGroupAltitude(m.Groups["alt"].Value);
            return $"RUNWAY {rwy} INITIAL ALTITUDE {alt} METERS";
        }

        // 初始爬升高度{1200}[米] / 起始高度{1200}[米]
        m = Regex.Match(clause, $@"^(?:初始爬升高度|起始高度)\s*(?<alt>{AltToken})\s*米?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"INITIAL CLIMB {WrapGroupAltitude(m.Groups["alt"].Value)} METERS";
        }

        // 预期[ILS/盲降/RNP/...]进近[跑道36L] / 跑道36L预期[ILS/盲降]进近
        m = Regex.Match(clause, $@"^(?:(?:跑道\s*(?<rwy1>{RwyList})|(?<rwy1>{RwyList})\s*跑道)\s*)?(?:预期|预计)\s*(?<app>ILS/DME|VOR/DME|ILS|RNP|RNAV|VOR|NDB|盲降|目视|仪表)\s*进近(?:\s*(?:跑道\s*(?<rwy2>{RwyList})|(?<rwy2>{RwyList})\s*跑道))?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var app = MapApproachZhToEn(m.Groups["app"].Value);
            var rwyRaw = m.Groups["rwy1"].Success ? m.Groups["rwy1"].Value : m.Groups["rwy2"].Value;
            if (!string.IsNullOrWhiteSpace(rwyRaw))
            {
                var (rwys, plural) = FormatRunwayListToEn(rwyRaw);
                return $"EXPECT {app} APPROACH {(plural ? "RUNWAYS" : "RUNWAY")} {rwys}";
            }

            return $"EXPECT {app} APPROACH";
        }

        // 跑道36L/36R用于起飞/离场/落地/着陆/进场/进近
        m = Regex.Match(clause, $@"^(?:跑道\s*(?<rwy>{RwyList})|(?<rwy>{RwyList})\s*跑道)\s*用于\s*(?<role>起飞|离场|落地|着陆|进场|进近|起降)$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var (rwys, plural) = FormatRunwayListToEn(m.Groups["rwy"].Value);
            var role = m.Groups["role"].Value switch
            {
                "起飞" or "离场" => "FOR DEPARTURE",
                "落地" or "着陆" => "FOR LANDING",
                "进场" or "进近" => "FOR ARRIVAL",
                _ => "FOR ARRIVAL AND DEPARTURE",
            };
            return $"{(plural ? "RUNWAYS" : "RUNWAY")} {rwys} {role}";
        }

        // 使用跑道36L和36R / 使用36L跑道 / 跑道36L使用中
        m = Regex.Match(clause, $@"^(?:使用\s*跑道\s*(?<rwy>{RwyList})|使用\s*(?<rwy>{RwyList})\s*跑道|跑道\s*(?<rwy>{RwyList})\s*使用中?)$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var (rwys, plural) = FormatRunwayListToEn(m.Groups["rwy"].Value);
            return $"{(plural ? "RUNWAYS" : "RUNWAY")} {rwys} IN USE";
        }

        // 起飞跑道 / 离场跑道 / 落地跑道 / 着陆跑道 / 进场跑道 / 起降跑道
        m = Regex.Match(clause, $@"^(?<role>起飞|离场|落地|着陆|进场|进近|起降)\s*跑道\s*(?<rwy>{RwyList})$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var (rwys, plural) = FormatRunwayListToEn(m.Groups["rwy"].Value);
            var prefix = m.Groups["role"].Value switch
            {
                "起飞" or "离场" => "DEPARTURE",
                "落地" or "着陆" => "LANDING",
                "进场" or "进近" => "ARRIVAL",
                _ => "ARRIVAL AND DEPARTURE",
            };
            return $"{prefix} {(plural ? "RUNWAYS" : "RUNWAY")} {rwys}";
        }

        // 跑道36L关闭
        m = Regex.Match(clause, $@"^(?:跑道\s*(?<rwy>{RwyList})|(?<rwy>{RwyList})\s*跑道)\s*关闭$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var (rwys, plural) = FormatRunwayListToEn(m.Groups["rwy"].Value);
            return $"{(plural ? "RUNWAYS" : "RUNWAY")} {rwys} CLOSED";
        }

        // 跑道36L湿/潮湿/干/积雪/结冰
        m = Regex.Match(clause, $@"^(?:跑道\s*(?<rwy>{RwyList})|(?<rwy>{RwyList})\s*跑道)\s*(?<state>干洁|潮湿|积雪|结冰|湿|干)$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var (rwys, plural) = FormatRunwayListToEn(m.Groups["rwy"].Value);
            var state = MapSurfaceZhToEn(m.Groups["state"].Value);
            return $"{(plural ? "RUNWAYS" : "RUNWAY")} {rwys} {state}";
        }

        // F与H之间的S7滑行道关闭 / 滑行道S7在F与H之间关闭
        m = Regex.Match(clause, $@"^(?<t1>{TwyToken})\s*(?:与|和|至|到)\s*(?<t2>{TwyToken})\s*之间的\s*(?<twy>{TwyToken})\s*滑行道\s*关闭$", RegexOptions.IgnoreCase);
        if (!m.Success)
        {
            m = Regex.Match(clause, $@"^滑行道\s*(?<twy>{TwyToken})\s*在\s*(?<t1>{TwyToken})\s*(?:与|和|至|到)\s*(?<t2>{TwyToken})\s*之间\s*关闭$", RegexOptions.IgnoreCase);
        }

        if (m.Success)
        {
            return $"TAXIWAY {FormatTaxiwayEn(m.Groups["twy"].Value)} BETWEEN {FormatTaxiwayEn(m.Groups["t1"].Value)} AND {FormatTaxiwayEn(m.Groups["t2"].Value)} CLOSED";
        }

        // 快速脱离道E3关闭
        m = Regex.Match(clause, $@"^(?:快速脱离道\s*(?<twy>{TwyToken})|(?<twy>{TwyToken})\s*快速脱离道)\s*关闭$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"RAPID EXIT TAXIWAY {FormatTaxiwayEn(m.Groups["twy"].Value)} CLOSED";
        }

        // 滑行道S7关闭 / S7滑行道关闭
        m = Regex.Match(clause, $@"^(?:滑行道\s*(?<twy>{TwyToken})|(?<twy>{TwyToken})\s*滑行道)\s*关闭$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"TAXIWAY {FormatTaxiwayEn(m.Groups["twy"].Value)} CLOSED";
        }

        // 放行/地面/塔台/进近频率121.6
        m = Regex.Match(clause, @"^(?<unit>放行|地面|塔台|进近)\s*频率\s*(?<freq>\d{3}\.\d{1,3})$");
        if (m.Success)
        {
            var unit = m.Groups["unit"].Value switch
            {
                "放行" => "DELIVERY",
                "地面" => "GROUND",
                "塔台" => "TOWER",
                _ => "APPROACH",
            };
            return $"{unit} FREQUENCY {m.Groups["freq"].Value}";
        }

        // 过渡高度 / 过渡高度层
        m = Regex.Match(clause, $@"^(?<kind>过渡高度层|过渡高度)\s*(?<alt>{AltToken})\s*米?$");
        if (m.Success)
        {
            var label = m.Groups["kind"].Value == "过渡高度层" ? "TRANSITION LEVEL" : "TRANSITION ALTITUDE";
            return $"{label} {WrapGroupAltitude(m.Groups["alt"].Value)} METERS";
        }

        // 场压 / 修正海压
        m = Regex.Match(clause, @"^(?<kind>场压|修正海压)\s*(?<val>\d{3,4})\s*(?:百帕|hPa)?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var label = m.Groups["kind"].Value == "场压" ? "QFE" : "QNH";
            return $"{label} {m.Groups["val"].Value}";
        }

        // Preserve unrecognized text as-is.
        return clause;
    }

    private static string TranslateClauseEnToZh(string clause)
    {
        if (string.IsNullOrWhiteSpace(clause))
            return string.Empty;

        var normalized = NormalizeSpaces(clause);

        var exact = TryTranslateExactEnToZh(normalized);
        if (exact != null)
            return exact;

        Match m;

        // RUNWAY 36L INITIAL ALTITUDE {1200} METERS
        m = Regex.Match(normalized, $@"^(?:RUNWAY|RWY)\s+(?<rwy>{RwyToken})\s+INITIAL\s+(?:ALTITUDE|CLIMB)\s+(?<alt>{AltToken})(?:\s*(?:METERS?|M))?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var rwy = CleanRunway(m.Groups["rwy"].Value);
            var alt = WrapGroupAltitude(m.Groups["alt"].Value);
            return $"跑道{rwy}起始高度{alt}";
        }

        // INITIAL CLIMB {1200} METERS
        m = Regex.Match(normalized, $@"^INITIAL\s+(?:CLIMB|ALTITUDE)\s+(?<alt>{AltToken})(?:\s*(?:METERS?|M))?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"初始爬升高度{WrapGroupAltitude(m.Groups["alt"].Value)}米";
        }

        // EXPECT ILS APPROACH [RUNWAY 36L]
        m = Regex.Match(normalized, $@"^EXPECT\s+(?<app>ILS\s+DME|VOR\s+DME|ILS|RNP|RNAV|VOR|NDB|VISUAL|INSTRUMENT)\s+APPROACH(?:\s+(?:RUNWAYS?|RWYS?)\s+(?<rwy>{RwyList}))?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var app = MapApproachEnToZh(m.Groups["app"].Value);
            if (m.Groups["rwy"].Success)
            {
                return $"预期{app}进近跑道{FormatRunwayListToZh(m.Groups["rwy"].Value)}";
            }

            return $"预期{app}进近";
        }

        // RUNWAY(S) 36L FOR DEPARTURE / LANDING / ARRIVAL
        m = Regex.Match(normalized, $@"^(?:RUNWAYS?|RWYS?)\s+(?<rwy>{RwyList})\s+FOR\s+(?<role>DEPARTURES?|LANDINGS?|ARRIVALS?|ARRIVAL\s+AND\s+DEPARTURE)$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var rwys = FormatRunwayListToZh(m.Groups["rwy"].Value);
            var roleUpper = m.Groups["role"].Value.ToUpperInvariant();
            var role = roleUpper.StartsWith("DEPART", StringComparison.Ordinal) ? "离场"
                : roleUpper.StartsWith("LAND", StringComparison.Ordinal) ? "着陆"
                : roleUpper.Contains("DEPART", StringComparison.Ordinal) ? "起降"
                : "进场";
            return $"跑道{rwys}用于{role}";
        }

        // RUNWAY(S) 36L IN USE
        m = Regex.Match(normalized, $@"^(?:RUNWAYS?|RWYS?)\s+(?<rwy>{RwyList})\s+IN\s+USE$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"使用跑道{FormatRunwayListToZh(m.Groups["rwy"].Value)}";
        }

        // DEPARTURE / LANDING / ARRIVAL RUNWAY(S) 36L
        m = Regex.Match(normalized, $@"^(?<role>DEPARTURE|LANDING|ARRIVAL|ARRIVAL\s+AND\s+DEPARTURE)\s+(?:RUNWAYS?|RWYS?)\s+(?<rwy>{RwyList})$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var rwys = FormatRunwayListToZh(m.Groups["rwy"].Value);
            var roleUpper = m.Groups["role"].Value.ToUpperInvariant();
            var prefix = roleUpper == "DEPARTURE" ? "离场"
                : roleUpper == "LANDING" ? "着陆"
                : roleUpper == "ARRIVAL" ? "进场"
                : "起降";
            return $"{prefix}跑道{rwys}";
        }

        // RUNWAY(S) 36L CLOSED
        m = Regex.Match(normalized, $@"^(?:RUNWAYS?|RWYS?)\s+(?<rwy>{RwyList})\s+(?:IS\s+|ARE\s+)?CLOSED$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"跑道{FormatRunwayListToZh(m.Groups["rwy"].Value)}关闭";
        }

        // RUNWAY(S) 36L WET / DAMP / DRY / SNOW COVERED / ICY
        m = Regex.Match(normalized, $@"^(?:RUNWAYS?|RWYS?)\s+(?<rwy>{RwyList})\s+(?:IS\s+|ARE\s+)?(?<state>SNOW\s+COVERED|DAMP|WET|DRY|ICY)$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"跑道{FormatRunwayListToZh(m.Groups["rwy"].Value)}{MapSurfaceEnToZh(m.Groups["state"].Value)}";
        }

        // TAXIWAY *S7 BETWEEN *F AND *H [IS] CLOSED
        m = Regex.Match(normalized, $@"^(?:TAXIWAY|TWY)\s+(?<twy>{TwyToken})\s+BETWEEN\s+(?<t1>{TwyToken})\s+AND\s+(?<t2>{TwyToken})\s+(?:IS\s+)?CLOSED$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"{CleanTaxiwayZh(m.Groups["t1"].Value)}与{CleanTaxiwayZh(m.Groups["t2"].Value)}之间的{CleanTaxiwayZh(m.Groups["twy"].Value)}滑行道关闭";
        }

        // RAPID EXIT TAXIWAY *E3 [IS] CLOSED
        m = Regex.Match(normalized, $@"^RAPID\s+EXIT\s+(?:TAXIWAY|TWY)\s+(?<twy>{TwyToken})\s+(?:IS\s+)?CLOSED$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"快速脱离道{CleanTaxiwayZh(m.Groups["twy"].Value)}关闭";
        }

        // TAXIWAY *S7 [IS] CLOSED
        m = Regex.Match(normalized, $@"^(?:TAXIWAY|TWY)\s+(?<twy>{TwyToken})\s+(?:IS\s+)?CLOSED$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"滑行道{CleanTaxiwayZh(m.Groups["twy"].Value)}关闭";
        }

        // DELIVERY / GROUND / TOWER / APPROACH FREQUENCY 121.6
        m = Regex.Match(normalized, @"^(?<unit>DELIVERY|GROUND|TOWER|APPROACH)\s+FREQUENCY\s+(?<freq>\d{3}\.\d{1,3})$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var unit = m.Groups["unit"].Value.ToUpperInvariant() switch
            {
                "DELIVERY" => "放行",
                "GROUND" => "地面",
                "TOWER" => "塔台",
                _ => "进近",
            };
            return $"{unit}频率{m.Groups["freq"].Value}";
        }

        // TRANSITION LEVEL / ALTITUDE {3600} METERS
        m = Regex.Match(normalized, $@"^TRANSITION\s+(?<kind>LEVEL|ALTITUDE)\s+(?<alt>{AltToken})(?:\s*(?:METERS?|M))?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var label = m.Groups["kind"].Value.Equals("LEVEL", StringComparison.OrdinalIgnoreCase) ? "过渡高度层" : "过渡高度";
            return $"{label}{WrapGroupAltitude(m.Groups["alt"].Value)}米";
        }

        // QFE / QNH 1018
        m = Regex.Match(normalized, @"^(?<kind>QFE|QNH)\s+(?<val>\d{3,4})(?:\s*(?:HPA|HECTOPASCALS?))?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var label = m.Groups["kind"].Value.Equals("QFE", StringComparison.OrdinalIgnoreCase) ? "场压" : "修正海压";
            return $"{label}{m.Groups["val"].Value}百帕";
        }

        // Preserve unrecognized text as-is.
        return clause;
    }

    private static string CleanRunway(string rwy) => rwy.Trim().TrimStart('^').ToUpperInvariant();

    private static string WrapGroupAltitude(string alt)
    {
        var digits = alt.Trim().Trim('{', '}');
        return $"{{{digits}}}";
    }

    private static string FormatTaxiwayEn(string twy)
    {
        var clean = twy.Trim().TrimStart('*').ToUpperInvariant();
        return "*" + clean;
    }

    private static string CleanTaxiwayZh(string twy) => twy.Trim().TrimStart('*').ToUpperInvariant();

    private static (string Formatted, bool IsPlural) FormatRunwayListToEn(string raw)
    {
        var items = Regex.Split(raw, @"\s*(?:,|，|/|、|和|及|AND)\s*", RegexOptions.IgnoreCase)
            .Select(CleanRunway)
            .Where(s => s.Length > 0)
            .ToList();
        if (items.Count <= 1)
            return (items.FirstOrDefault() ?? "", false);
        if (items.Count == 2)
            return ($"{items[0]} AND {items[1]}", true);
        return ($"{string.Join(", ", items[..^1])} AND {items[^1]}", true);
    }

    private static string FormatRunwayListToZh(string raw)
    {
        var items = Regex.Split(raw, @"\s*(?:,|，|/|、|和|及|AND)\s*", RegexOptions.IgnoreCase)
            .Select(CleanRunway)
            .Where(s => s.Length > 0)
            .ToList();
        if (items.Count <= 1)
            return items.FirstOrDefault() ?? "";
        if (items.Count == 2)
            return $"{items[0]}和{items[1]}";
        return $"{string.Join("、", items[..^1])}和{items[^1]}";
    }

    private static string MapApproachZhToEn(string zh)
    {
        foreach (var (z, e) in s_approachTypes)
        {
            if (string.Equals(zh, z, StringComparison.OrdinalIgnoreCase))
                return e;
        }

        return zh.ToUpperInvariant();
    }

    private static string MapApproachEnToZh(string en)
    {
        var norm = NormalizeSpaces(en);
        foreach (var (z, e) in s_approachTypes)
        {
            if (string.Equals(norm, e, StringComparison.OrdinalIgnoreCase))
                return z == "盲降" ? "ILS" : z;
        }

        return norm;
    }

    private static string MapSurfaceZhToEn(string zh)
    {
        foreach (var (z, e) in s_surfaceStates)
        {
            if (z == zh)
                return e;
        }

        return zh;
    }

    private static string MapSurfaceEnToZh(string en)
    {
        var norm = NormalizeSpaces(en);
        foreach (var (z, e) in s_surfaceStates)
        {
            if (string.Equals(norm, e, StringComparison.OrdinalIgnoreCase))
                return z;
        }

        return norm;
    }

    private static string NormalizeSpaces(string text) => MultiSpaceRegex().Replace(text, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();
}
