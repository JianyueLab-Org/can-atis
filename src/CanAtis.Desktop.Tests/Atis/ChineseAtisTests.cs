using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using CanAtis.Atis;
using CanAtis.Atis.Extensions;
using CanAtis.Atis.Nodes;
using CanAtis.NavData;
using CanAtis.Networking;
using CanAtis.Profiles.AtisFormat;
using CanAtis.Profiles.Models;
using CanAtis.Sessions;
using CanAtis.TextToSpeech;
using CanAtis.Ui.ViewModels.AtisConfiguration;
using CanAtis.Weather;
using CanAtis.Weather.Decoder;
using CanAtis.Weather.Decoder.Entity;
using Xunit;

namespace CanAtis.Desktop.Tests.Atis;

public class ChineseAtisTests
{
    [Theory]
    [InlineData("1500", "幺五洞洞")]
    [InlineData("180", "幺八洞")]
    [InlineData("04", "洞四")]
    [InlineData("210", "两幺洞")]
    [InlineData("1018", "幺洞幺八")]
    [InlineData("121.6", "幺两幺点六")]
    [InlineData("-01", "负洞幺")]
    [InlineData("-13", "负幺三")]
    [InlineData("7", "拐")]
    [InlineData("09", "洞九")]
    public void ToChineseSerialFormat_FollowsMht4014Digits(string input, string expected)
    {
        Assert.Equal(expected, input.ToChineseSerialFormat());
    }

    [Theory]
    [InlineData(0, "零")]
    [InlineData(-5, "负五")]
    [InlineData(12, "十二")]
    [InlineData(200, "两百")]
    [InlineData(900, "九百")]
    [InlineData(1000, "一千")]
    [InlineData(1005, "一千零五")]
    [InlineData(1050, "一千零五十")]
    [InlineData(1200, "一千二百")]
    [InlineData(1500, "一千五百")]
    [InlineData(2000, "两千")]
    [InlineData(3600, "三千六百")]
    public void ToChineseGroupForm_FormatsNumbers(int value, string expected)
    {
        Assert.Equal(expected, value.ToChineseGroupForm());
    }

    [Fact]
    public async Task StandardBeijingCapitalBilingualAtis_GeneratesChineseThenEnglish()
    {
        var station = new AtisStation
        {
            Identifier = "ZBAA",
            Name = "北京首都国际机场",
            AtisType = AtisType.Departure,
        };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = false;
        station.AtisFormat.ClosingStatement.Template.Voice =
            "首次与管制员联络时报告您已收到通播{letter|word}并确认能否执行RNAV程序。";
        station.AtisFormat.ClosingStatement.Template.Text =
            "首次与管制员联络时报告您已收到通播{letter}并确认能否执行RNAV程序。";

        var preset = new AtisPreset
        {
            Name = "离场",
            Template = ChineseAtisFormat.DefaultPresetTemplate,
            AirportConditions = "跑道独立平行离场，跑道36L起始高度{1200}，跑道36R起始高度{1500}，跑道01起始高度{900}。",
            Notams = "放行频率121.6。地面滑行时请把应答机设置在S模式。如果需要全跑道起飞，请在申请放行许可时向管制员申请。F与H之间的S7滑行道关闭。本场RNAV离场可用。",
        };

        var metar = new MetarDecoder().ParseNotStrict(
            "ZBAA 091500Z 18004MPS 150V210 CAVOK M01/M13 Q1018");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        var voice = (await builder.BuildVoiceAtis(station, preset, 'I', metar, CancellationToken.None)).SpokenText!;
        var text = (await builder.BuildTextAtis(station, preset, 'I', metar, CancellationToken.None))!;

        var expectedChineseVoice =
            "北京首都国际机场情报通播INDIA，幺五洞洞UTC。" +
            "跑道独立平行离场，跑道三六左起始高度一千二百，跑道三六右起始高度一千五百，跑道洞幺起始高度九百。" +
            "风向幺八洞度，风速洞四米每秒，风向变化幺五洞度到两幺洞度。CAV OK。" +
            "气温负洞幺摄氏度，露点负幺三摄氏度，修正海压幺洞幺八百帕。" +
            "放行频率幺两幺点六。地面滑行时请把应答机设置在S模式。" +
            "如果需要全跑道起飞，请在申请放行许可时向管制员申请。" +
            "Foxtrot与Hotel之间的Sierra 拐 滑行道关闭。本场RNAV离场可用。" +
            "首次与管制员联络时报告您已收到通播INDIA并确认能否执行RNAV程序。";

        var voiceParts = voice.Split("\n\n");
        Assert.Equal(2, voiceParts.Length);
        Assert.Equal(expectedChineseVoice, voiceParts[0]);

        var englishVoice = voiceParts[1];
        Assert.Contains("ZBAA INTERNATIONAL AIRPORT DEPARTURE INFORMATION INDIA", englishVoice);
        Assert.Contains("ONE FIVE ZERO ZERO ZULU", englishVoice);
        Assert.Contains("WIND ONE EIGHT ZERO DEGREES ZERO FOUR METERS PER SECOND", englishVoice);
        Assert.Contains("WIND VARIABLE BETWEEN ONE FIVE ZERO AND TWO ONE ZERO DEGREES", englishVoice);
        Assert.Contains("CAV OK", englishVoice);
        Assert.Contains("TEMPERATURE MINUS ZERO ONE", englishVoice);
        Assert.Contains("DEWPOINT MINUS ONE THREE", englishVoice);
        Assert.Contains("QNH ONE ZERO ONE EIGHT", englishVoice);
        Assert.Contains("ADVISE ON INITIAL CONTACT, YOU HAVE INFORMATION INDIA", englishVoice);

        var textParts = text.Split('\n');
        Assert.Equal(2, textParts.Length);
        Assert.Contains("北京首都国际机场情报通播I，1500UTC。", textParts[0]);
        Assert.Contains("风向180度，风速04米每秒，风向变化150度到210度。", textParts[0]);
        Assert.Contains("气温-01摄氏度，露点-13摄氏度，修正海压1018百帕。", textParts[0]);
        Assert.DoesNotContain("。。", textParts[0]);

        Assert.Contains("ZBAA DEPARTURE INFORMATION I, 1500Z.", textParts[1]);
        Assert.Contains("18004MPS 150V210", textParts[1]);
        Assert.Contains("CAVOK", textParts[1]);
        Assert.Contains("M01/M13", textParts[1]);
        Assert.Contains("Q1018", textParts[1]);
        Assert.Contains("ADVS YOU HAVE INFO I.", textParts[1]);

        // Bilingual multi-line text wraps cleanly to <= 64 chars per line for FSD.
        var fsdLines = NetworkConnection.FormatAtisText(text, wrapMultiline: true);
        Assert.All(fsdLines, line => Assert.True(line.Length <= 64));
    }

    [Fact]
    public async Task EnglishOnlyStation_DoesNotIncludeChineseAtis()
    {
        var station = new AtisStation
        {
            Identifier = "ZBAA",
            Name = "Beijing",
            AtisType = AtisType.Combined,
            UseChineseAtis = false,
        };
        station.AtisVoice.UseTextToSpeech = false;

        var preset = new AtisPreset
        {
            Name = "DEFAULT",
            Template = "[FACILITY] ATIS INFO [ATIS_CODE] [TIME]. [WX]. [NOTAMS]",
            Notams = "TWY A CLOSED.",
        };
        var metar = new MetarDecoder().ParseNotStrict(
            "ZBAA 091500Z 18004MPS CAVOK M01/M13 Q1018");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        var voice = (await builder.BuildVoiceAtis(station, preset, 'I', metar, CancellationToken.None)).SpokenText!;
        var text = (await builder.BuildTextAtis(station, preset, 'I', metar, CancellationToken.None))!;

        Assert.DoesNotContain("\n", voice);
        Assert.DoesNotContain("情报通播", voice);
        Assert.DoesNotContain("情报通播", text);
        Assert.Contains("NOTICES TO AIR MISSIONS:", voice);
        Assert.Contains("NOTAMS...", text);
    }

    [Fact]
    public async Task BilingualVoiceSynthesis_SynthesizesChineseThenSilenceThenEnglishWithAppropriateVoices()
    {
        var tts = new FakeTtsService
        {
            VoiceList =
            [
                new VoiceMetaData { Name = "Huge Harry", Id = "huge-harry" },
                new VoiceMetaData { Name = "Windows: Default", Id = "windows:default" },
                new VoiceMetaData { Name = "Windows: Microsoft Huihui Desktop", Id = "windows:huihui" },
                new VoiceMetaData { Name = "Windows: Microsoft Zira Desktop", Id = "windows:zira" },
            ],
        };

        var station = new AtisStation
        {
            Identifier = "ZBAA",
            Name = "北京首都国际机场",
            AtisType = AtisType.Combined,
        };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = true;
        station.AtisVoice.Voice = "Windows: Microsoft Huihui Desktop";

        var preset = new AtisPreset { Name = "综合", Template = ChineseAtisFormat.DefaultPresetTemplate };
        var metar = new MetarDecoder().ParseNotStrict("ZBAA 091500Z 18004MPS CAVOK M01/M13 Q1018");
        var builder = new AtisBuilder(null!, new FakeNavData(), tts, new FakeMetarRepository(), null!);

        var response = await builder.BuildVoiceAtis(station, preset, 'I', metar, CancellationToken.None);

        Assert.Equal(2, tts.Calls.Count);
        Assert.Contains("北京首都国际机场情报通播INDIA", tts.Calls[0].Text);
        Assert.Equal("Windows: Microsoft Huihui Desktop", tts.Calls[0].Voice);
        Assert.Contains("ZBAA INTERNATIONAL AIRPORT INFORMATION INDIA", tts.Calls[1].Text);
        Assert.Equal("Windows: Microsoft Zira Desktop", tts.Calls[1].Voice);

        Assert.NotNull(response.AudioBytes);
        // 4 bytes zh + 96000 bytes (1s 48kHz 16-bit mono silence) + 4 bytes en
        Assert.Equal(4 + 96_000 + 4, response.AudioBytes!.Length);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, response.AudioBytes[..4]);
        Assert.All(response.AudioBytes[4..(4 + 96_000)], b => Assert.Equal(0, b));
        Assert.Equal(new byte[] { 5, 6, 7, 8 }, response.AudioBytes[^4..]);
    }

    [Fact]
    public async Task BilingualVoiceSynthesis_RoutesChineseToWindowsWhenCanTtsSelectedForEnglish()
    {
        var tts = new FakeTtsService
        {
            VoiceList =
            [
                new VoiceMetaData { Name = "Huge Harry", Id = "huge-harry" },
                new VoiceMetaData { Name = "Windows: Microsoft Huihui Desktop", Id = "windows:huihui" },
            ],
        };

        var station = new AtisStation
        {
            Identifier = "ZBAA",
            Name = "北京首都国际机场",
            AtisType = AtisType.Combined,
        };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = true;
        station.AtisVoice.Voice = "Huge Harry";

        var preset = new AtisPreset { Name = "综合", Template = ChineseAtisFormat.DefaultPresetTemplate };
        var metar = new MetarDecoder().ParseNotStrict("ZBAA 091500Z 18004MPS CAVOK M01/M13 Q1018");
        var builder = new AtisBuilder(null!, new FakeNavData(), tts, new FakeMetarRepository(), null!);

        await builder.BuildVoiceAtis(station, preset, 'I', metar, CancellationToken.None);

        Assert.Equal(2, tts.Calls.Count);
        Assert.Equal("Windows: Microsoft Huihui Desktop", tts.Calls[0].Voice);
        Assert.Equal("Huge Harry", tts.Calls[1].Voice);
    }

    [Fact]
    public async Task ChineseAtis_FormatsComplexWeatherRvrCloudsTrendAndWindShear()
    {
        var station = new AtisStation
        {
            Identifier = "ZSPD",
            Name = "上海浦东国际机场",
            AtisType = AtisType.Combined,
        };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = false;
        station.AtisFormat.TransitionLevel.Values.Add(new TransitionLevelMeta(980, 1050, 3600));

        var preset = new AtisPreset
        {
            Name = "综合",
            Template = ChineseAtisFormat.DefaultPresetTemplate,
        };

        var metar = new MetarDecoder().ParseNotStrict(
            "ZSPD 091530Z 25009G15KT 0800 R35L/0600U +TSRA FEW015 BKN030CB 25/24 Q1015 WS R35L NOSIG");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        var voice = (await builder.BuildVoiceAtis(station, preset, 'A', metar, CancellationToken.None)).SpokenText!;
        var parts = voice.Split("\n\n");
        Assert.Equal(2, parts.Length);

        var zh = parts[0];
        Assert.Contains("上海浦东国际机场情报通播ALPHA，幺五三洞UTC。", zh);
        Assert.Contains("风向两五洞度，风速洞九节，阵风幺五节。", zh);
        Assert.Contains("能见度八百米。", zh);
        Assert.Contains("跑道三五左跑道视程六百米，呈上升趋势。", zh);
        Assert.Contains("雷暴伴大雨。", zh);
        Assert.Contains("少云，云底高四百五十米，多云，云底高九百米积雨云。", zh);
        Assert.Contains("气温两五摄氏度，露点两四摄氏度，修正海压幺洞幺五百帕。", zh);
        Assert.Contains("跑道三五左有风切变。", zh);
        Assert.Contains("趋势，无显著变化。", zh);
        Assert.Contains("过渡高度层三千六百米。", zh);
        Assert.Contains("首次与管制员联络时报告您已收到通播ALPHA。", zh);
        Assert.DoesNotContain("。。", zh);

        var en = parts[1];
        Assert.Contains("ZSPD INTERNATIONAL AIRPORT INFORMATION ALPHA", en);
        Assert.Contains("TRANSITION LEVEL THREE SIX ZERO ZERO", en);
        Assert.Contains("QNH ONE ZERO ONE FIVE", en);
    }

    [Fact]
    public async Task ChineseAtis_HandlesCalmWindUnlimitedVisibilityContractionsAndCaretRunway()
    {
        var station = new AtisStation
        {
            Identifier = "ZGGG",
            Name = "广州白云国际机场",
            AtisType = AtisType.Arrival,
        };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = false;
        station.Contractions.Add(new ContractionMeta { VariableName = "ILS", Text = "ILS", Voice = "盲降" });

        var preset = new AtisPreset
        {
            Name = "进场",
            Template = ChineseAtisFormat.DefaultPresetTemplate,
            AirportConditions = "预期@ILS进近，使用^02L和^02R。",
        };

        var metar = new MetarDecoder().ParseNotStrict(
            "ZGGG 091600Z 00000MPS 9999 NSC 22/18 Q1012");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        var voice = (await builder.BuildVoiceAtis(station, preset, 'B', metar, CancellationToken.None)).SpokenText!;
        var text = (await builder.BuildTextAtis(station, preset, 'B', metar, CancellationToken.None))!;

        Assert.Contains("预期盲降进近，使用洞两左和洞两右。", voice);
        Assert.Contains("静风。", voice);
        Assert.Contains("能见度十公里以上。", voice);
        Assert.Contains("无重要云。", voice);
        Assert.Contains("ZGGG INTERNATIONAL AIRPORT ARRIVAL INFORMATION BRAVO", voice);
        Assert.Contains("WIND CALM", voice);
        Assert.Contains("使用02L和02R。", text);

        // Spoken text tooltip preview must keep Chinese characters.
        Assert.Equal("Sierra 拐", builder.GetSpokenText("*S7", station));
        Assert.Equal("三六左", builder.GetSpokenText("^36L", station));
    }

    [Fact]
    public void AtisStation_UseChineseAtis_SerializesAndDefaultsToFalse()
    {
        var englishJson = """{"identifier":"ZGGG","name":"Guangzhou"}""";
        var english = JsonSerializer.Deserialize(englishJson, SourceGenerationContext.NewDefault.AtisStation)!;
        Assert.False(english.UseChineseAtis);

        var chinese = new AtisStation { Identifier = "ZBAA", Name = "北京首都国际机场" };
        ChineseAtisFormat.ApplyTo(chinese);
        var json = JsonSerializer.Serialize(chinese, SourceGenerationContext.NewDefault.AtisStation);
        var roundTrip = JsonSerializer.Deserialize(json, SourceGenerationContext.NewDefault.AtisStation)!;

        Assert.True(roundTrip.UseChineseAtis);
        Assert.Equal("修正海压{altimeter|hpa}百帕", roundTrip.AtisFormat.Altimeter.Template.Voice);
        Assert.True(roundTrip.Clone().UseChineseAtis);
    }

    [Fact]
    public void FindPreferredChineseAndEnglishVoices_SelectAppropriateWindowsVoices()
    {
        var voices = new List<VoiceMetaData>
        {
            new() { Name = "Huge Harry", Id = "huge-harry" },
            new() { Name = "Windows: Default", Id = "windows:default" },
            new() { Name = "Windows: Microsoft Zira Desktop", Id = "windows:zira" },
            new() { Name = "Windows: Microsoft Huihui Desktop - Chinese (Simplified)", Id = "windows:huihui" },
        };

        Assert.Equal(
            "Windows: Microsoft Huihui Desktop - Chinese (Simplified)",
            ChineseAtisFormat.FindPreferredChineseVoice(voices));
        Assert.Equal(
            "Windows: Microsoft Zira Desktop",
            ChineseAtisFormat.FindPreferredEnglishWindowsVoice(voices));
    }

    [Fact]
    public async Task BilingualAtis_UsesChineseTemplateAndEnglishTemplateIndependently()
    {
        var station = new AtisStation
        {
            Identifier = "ZBAA",
            Name = "北京首都国际机场",
            AtisType = AtisType.Arrival,
        };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = false;

        var preset = new AtisPreset
        {
            Name = "进场",
            Template = "[FACILITY] ARRIVAL INFO [ATIS_CODE] [TIME]. EXPECT ILS RWY 36R. [WX].",
            ChineseTemplate = "[FACILITY]进场通播[ATIS_CODE]，[TIME]。预期盲降36R。[WX]。",
        };

        var metar = new MetarDecoder().ParseNotStrict(
            "ZBAA 091500Z 18004MPS CAVOK M01/M13 Q1018");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        var voice = (await builder.BuildVoiceAtis(station, preset, 'I', metar, CancellationToken.None)).SpokenText!;
        var text = (await builder.BuildTextAtis(station, preset, 'I', metar, CancellationToken.None))!;

        var voiceParts = voice.Split("\n\n");
        Assert.Equal(2, voiceParts.Length);
        Assert.Contains("北京首都国际机场进场通播INDIA，幺五洞洞UTC。预期盲降三六右。", voiceParts[0]);
        Assert.Contains("首次与管制员联络时报告您已收到通播INDIA。", voiceParts[0]);
        Assert.Contains("ZBAA INTERNATIONAL AIRPORT ARRIVAL INFO INDIA ONE FIVE ZERO ZERO ZULU. EXPECT ILS RUNWAY THREE SIX RIGHT.", voiceParts[1]);
        Assert.Contains("ADVISE ON INITIAL CONTACT, YOU HAVE INFORMATION INDIA", voiceParts[1]);

        var textParts = text.Split('\n');
        Assert.Equal(2, textParts.Length);
        Assert.Contains("北京首都国际机场进场通播I，1500UTC。预期盲降36R。", textParts[0]);
        Assert.Contains("ZBAA ARRIVAL INFO I 1500Z. EXPECT ILS RWY 36R.", textParts[1]);
        Assert.Contains("Q1018. ADVS YOU HAVE INFO I.", textParts[1]);
    }

    [Fact]
    public void AtisPreset_ChineseTemplate_SerializesAndClones()
    {
        var legacyJson = """{"name":"DEFAULT","template":"[FACILITY] ATIS"}""";
        var legacy = JsonSerializer.Deserialize(legacyJson, SourceGenerationContext.NewDefault.AtisPreset)!;
        Assert.Null(legacy.ChineseTemplate);

        var preset = new AtisPreset
        {
            Name = "进场",
            Template = "[FACILITY] INFO [ATIS_CODE]",
            ChineseTemplate = ChineseAtisFormat.DefaultPresetTemplate,
            EnglishAirportConditions = "RUNWAY 36L IN USE.",
            EnglishNotams = "VISUAL APPROACH IN PROGRESS.",
        };
        var json = JsonSerializer.Serialize(preset, SourceGenerationContext.NewDefault.AtisPreset);
        var roundTrip = JsonSerializer.Deserialize(json, SourceGenerationContext.NewDefault.AtisPreset)!;

        Assert.Equal(ChineseAtisFormat.DefaultPresetTemplate, roundTrip.ChineseTemplate);
        Assert.Equal(ChineseAtisFormat.DefaultPresetTemplate, roundTrip.Clone().ChineseTemplate);
        Assert.Equal("RUNWAY 36L IN USE.", roundTrip.EnglishAirportConditions);
        Assert.Equal("RUNWAY 36L IN USE.", roundTrip.Clone().EnglishAirportConditions);
        Assert.Equal("VISUAL APPROACH IN PROGRESS.", roundTrip.EnglishNotams);
        Assert.Equal("VISUAL APPROACH IN PROGRESS.", roundTrip.Clone().EnglishNotams);
    }

    [Theory]
    [InlineData(
        "跑道独立平行离场，跑道36L起始高度{1200}，跑道36R起始高度{1500}，跑道01起始高度{900}。",
        "RUNWAY INDEPENDENT PARALLEL DEPARTURES, RUNWAY 36L INITIAL ALTITUDE {1200} METERS, RUNWAY 36R INITIAL ALTITUDE {1500} METERS, RUNWAY 01 INITIAL ALTITUDE {900} METERS.")]
    [InlineData(
        "预期ILS进近，注意相关平行进近，使用跑道36L、36R和01。",
        "EXPECT ILS APPROACH, CAUTION DEPENDENT PARALLEL APPROACHES, RUNWAYS 36L, 36R AND 01 IN USE.")]
    [InlineData(
        "跑道独立平行离场，离场跑道18R、18L和19。",
        "RUNWAY INDEPENDENT PARALLEL DEPARTURES, DEPARTURE RUNWAYS 18R, 18L AND 19.")]
    [InlineData(
        "预期ILS进近跑道36L。使用跑道36L和36R。",
        "EXPECT ILS APPROACH RUNWAY 36L. RUNWAYS 36L AND 36R IN USE.")]
    [InlineData(
        "F与H之间的S7滑行道关闭。实施低能见度运行程序。",
        "TAXIWAY *S7 BETWEEN *F AND *H CLOSED. LOW VISIBILITY PROCEDURES IN FORCE.")]
    [InlineData(
        "放行频率121.6。地面滑行时请把应答机设置在S模式。",
        "DELIVERY FREQUENCY 121.6. PLEASE SET TRANSPONDER ON MODE *S WHILE TAXIING.")]
    public void AirportConditionsTranslator_TranslatesChineseAndEnglishBidirectionally(string zh, string en)
    {
        Assert.Equal(en, AirportConditionsTranslator.TranslateToEnglish(zh));
        Assert.Equal(zh, AirportConditionsTranslator.TranslateToChinese(en));
    }

    [Fact]
    public void AirportConditionsTranslator_PreservesUnknownManualText()
    {
        Assert.Equal("CUSTOM NOTICE.", AirportConditionsTranslator.TranslateToEnglish("CUSTOM NOTICE"));
        Assert.Equal("自定义提示。", AirportConditionsTranslator.TranslateToChinese("自定义提示"));
    }

    [Fact]
    public async Task BilingualAtis_UsesManualOrAutoTranslatedEnglishAirportConditionsInMht4034Order()
    {
        var station = new AtisStation
        {
            Identifier = "ZBAA",
            Name = "北京首都国际机场",
            AtisType = AtisType.Departure,
        };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = false;

        var metar = new MetarDecoder().ParseNotStrict(
            "ZBAA 091500Z 18004MPS CAVOK M01/M13 Q1018");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        // Auto-translated when EnglishAirportConditions and EnglishNotams are empty:
        var autoPreset = new AtisPreset
        {
            Name = "离场",
            Template = "[FACILITY] INFORMATION [ATIS_CODE], [TIME]. [ARPT_COND] [WX] [NOTAMS]",
            ChineseTemplate = ChineseAtisFormat.DefaultPresetTemplate,
            AirportConditions = "跑道独立平行离场，跑道36L起始高度{1200}。",
            Notams = "目视进近正在实施。",
        };
        var autoVoice = (await builder.BuildVoiceAtis(station, autoPreset, 'I', metar, CancellationToken.None)).SpokenText!;
        var autoParts = autoVoice.Split("\n\n");
        var enAuto = autoParts[1];
        Assert.Contains("RUNWAY INDEPENDENT PARALLEL DEPARTURES, RUNWAY THREE SIX LEFT INITIAL ALTITUDE ONE THOUSAND TWO HUNDRED METERS.", enAuto);
        Assert.Contains("VISUAL APPROACH IN PROGRESS.", enAuto);
        Assert.DoesNotContain("NOTICES TO AIR MISSIONS", enAuto);
        var autoText = (await builder.BuildTextAtis(station, autoPreset, 'I', metar, CancellationToken.None))!;
        var enAutoText = autoText.Split('\n')[1];
        Assert.Contains("VISUAL APPROACH IN PROGRESS.", enAutoText);
        Assert.DoesNotContain("NOTAMS...", enAutoText);
        // MH/T 4034-2012 order: TIME -> ARPT_COND -> WX -> NOTAMS
        Assert.True(enAuto.IndexOf("ONE FIVE ZERO ZERO ZULU", System.StringComparison.Ordinal) <
                    enAuto.IndexOf("RUNWAY INDEPENDENT PARALLEL DEPARTURES", System.StringComparison.Ordinal));
        Assert.True(enAuto.IndexOf("RUNWAY INDEPENDENT PARALLEL DEPARTURES", System.StringComparison.Ordinal) <
                    enAuto.IndexOf("WIND ONE EIGHT ZERO DEGREES", System.StringComparison.Ordinal));
        Assert.True(enAuto.IndexOf("WIND ONE EIGHT ZERO DEGREES", System.StringComparison.Ordinal) <
                    enAuto.IndexOf("VISUAL APPROACH IN PROGRESS", System.StringComparison.Ordinal));

        // Manual English overrides take precedence:
        autoPreset.EnglishAirportConditions = "INDEPENDENT PARALLEL DEPARTURES, RWY 36L CLIMB {1200} METERS.";
        autoPreset.EnglishNotams = "CUSTOM ENGLISH NOTAM.";
        var manualVoice = (await builder.BuildVoiceAtis(station, autoPreset, 'I', metar, CancellationToken.None)).SpokenText!;
        var enManual = manualVoice.Split("\n\n")[1];
        Assert.Contains("INDEPENDENT PARALLEL DEPARTURES, RUNWAY THREE SIX LEFT CLIMB ONE THOUSAND TWO HUNDRED METERS.", enManual);
        Assert.Contains("CUSTOM ENGLISH NOTAM.", enManual);
    }

    [Fact]
    public void SwitchLanguageFormat_BacksUpAndRestoresPreviousLanguageFormatting()
    {
        var station = new AtisStation
        {
            Identifier = "ZBAA",
            Name = "Beijing",
            AirportConditionsSeparator = " // ",
            NotamsSeparator = " -- ",
        };
        station.AtisFormat.Altimeter.Template.Text = "CUSTOM QNH {altimeter|hpa}";

        ChineseAtisFormat.SwitchLanguageFormat(station, useChinese: true);
        Assert.True(station.UseChineseAtis);
        Assert.Equal("。", station.AirportConditionsSeparator);
        Assert.Equal("修正海压{altimeter|hpa}百帕", station.AtisFormat.Altimeter.Template.Text);
        Assert.NotNull(station.PreviousLanguageFormat);

        station.AtisFormat.Altimeter.Template.Text = "自定义海压{altimeter|hpa}";
        station.NotamsSeparator = "；";

        var roundTrip = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(station, SourceGenerationContext.NewDefault.AtisStation),
            SourceGenerationContext.NewDefault.AtisStation)!;

        ChineseAtisFormat.SwitchLanguageFormat(roundTrip, useChinese: false);
        Assert.False(roundTrip.UseChineseAtis);
        Assert.Equal(" // ", roundTrip.AirportConditionsSeparator);
        Assert.Equal(" -- ", roundTrip.NotamsSeparator);
        Assert.Equal("CUSTOM QNH {altimeter|hpa}", roundTrip.AtisFormat.Altimeter.Template.Text);

        ChineseAtisFormat.SwitchLanguageFormat(roundTrip, useChinese: true);
        Assert.True(roundTrip.UseChineseAtis);
        Assert.Equal("；", roundTrip.NotamsSeparator);
        Assert.Equal("自定义海压{altimeter|hpa}", roundTrip.AtisFormat.Altimeter.Template.Text);

        // If user toggled back to English without replacing formatting, the backup still holds English and must not load as Chinese.
        roundTrip.UseChineseAtis = false;
        ChineseAtisFormat.SwitchLanguageFormat(roundTrip, useChinese: true);
        Assert.Equal("修正海压{altimeter|hpa}百帕", roundTrip.AtisFormat.Altimeter.Template.Text);
    }

    [Fact]
    public async Task CreateCompanionEnglish_CopiesContractionsStaticDefinitionsSeparatorsAndFaaIdentity()
    {
        var station = new AtisStation
        {
            Identifier = "ZBAA",
            Name = "北京首都国际机场",
            AtisType = AtisType.Combined,
        };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = false;
        station.AirportConditionsBeforeFreeText = true;
        station.AirportConditionsSeparator = " ; ";
        station.NotamsBeforeFreeText = false;
        station.Contractions.Add(new ContractionMeta { VariableName = "LVP", Text = "LOW VIS PROC", Voice = "LOW VISIBILITY PROCEDURES" });
        station.AirportConditionDefinitions.Add(new StaticDefinition("@LVP", 1, enabled: true));
        station.AirportConditionDefinitions.Add(new StaticDefinition("RWY 36L WET", 2, enabled: true));
        station.NotamDefinitions.Add(new StaticDefinition("TWY A CLSD", 1, enabled: true));
        station.NotamDefinitions.Add(new StaticDefinition("CRANE EAST", 2, enabled: true));

        var preset = new AtisPreset
        {
            Name = "综合",
            Template = "[FACILITY] INFO [ATIS_CODE] [TIME]. [ARPT_COND]. [NOTAMS]",
            ChineseTemplate = ChineseAtisFormat.DefaultPresetTemplate,
            EnglishAirportConditions = "FREE COND",
            EnglishNotams = "FREE NOTAM",
        };
        var metar = new MetarDecoder().ParseNotStrict("ZBAA 091500Z 18004MPS CAVOK 10/02 Q1018");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        var enText = (await builder.BuildTextAtis(station, preset, 'A', metar, CancellationToken.None))!.Split('\n')[1];
        var enVoice = (await builder.BuildVoiceAtis(station, preset, 'A', metar, CancellationToken.None)).SpokenText!.Split("\n\n")[1];

        Assert.Contains("LOW VIS PROC ; RWY 36L WET FREE COND", enText);
        Assert.Contains("LOW VISIBILITY PROCEDURES ; RUNWAY THREE SIX LEFT WET FREE COND", enVoice);
        // Default Chinese "。" separator normalizes to English ". " between static definitions.
        Assert.Contains("TWY A CLSD. CRANE EAST", enText);
        Assert.DoesNotContain("。", enText);
        Assert.True(enText.IndexOf("FREE NOTAM", System.StringComparison.Ordinal) <
                    enText.IndexOf("TWY A CLSD", System.StringComparison.Ordinal));

        // FAA station identifier preserves IsFaaAtis (transition level is omitted in companion English half).
        station.Identifier = "KLAX";
        station.AtisFormat.TransitionLevel.Values.Add(new TransitionLevelMeta(980, 1050, 3600));
        preset.Template = "[FACILITY] INFO [ATIS_CODE]. [TL]";
        var faaMetar = new MetarDecoder().ParseNotStrict("KLAX 091500Z 25008KT CAVOK 18/10 Q1015");
        var faaEnText = (await builder.BuildTextAtis(station, preset, 'A', faaMetar, CancellationToken.None))!.Split('\n')[1];
        Assert.DoesNotContain("TL 3600", faaEnText);
    }

    [Fact]
    public void FindPreferredChineseVoice_AndIsWindowsVoiceName_DoNotFallBackToNonChineseVoices()
    {
        var nonChineseVoices = new List<VoiceMetaData>
        {
            new() { Name = "Huge Harry", Id = "huge-harry" },
            new() { Name = "Windows: Default", Id = "windows:default" },
            new() { Name = "Windows: Microsoft Zira Desktop", Id = "windows:zira" },
        };

        Assert.Null(ChineseAtisFormat.FindPreferredChineseVoice(nonChineseVoices));
        Assert.Null(ChineseAtisFormat.FindPreferredChineseVoice([new() { Name = "Huge Harry", Id = "huge-harry" }]));
        Assert.True(TextToSpeechService.IsWindowsVoiceName("Windows: Microsoft Huihui Desktop"));
        Assert.True(TextToSpeechService.IsWindowsVoiceName("windows:huihui"));
        Assert.False(TextToSpeechService.IsWindowsVoiceName("Huge Harry"));
        Assert.False(TextToSpeechService.IsWindowsVoiceName(null));
    }

    [Fact]
    public async Task BilingualVoiceSynthesis_RejectsMissingChineseVoiceAndWavPack()
    {
        var metar = new MetarDecoder().ParseNotStrict("ZBAA 091500Z 18004MPS CAVOK 10/02 Q1018");
        var preset = new AtisPreset { Name = "综合", Template = ChineseAtisFormat.DefaultPresetTemplate };

        static AtisStation MakeStation(string voice, bool useWavPack = false)
        {
            var s = new AtisStation { Identifier = "ZBAA", Name = "北京首都国际机场" };
            ChineseAtisFormat.ApplyTo(s);
            s.AtisVoice.UseTextToSpeech = !useWavPack;
            s.AtisVoice.UseWavPack = useWavPack;
            s.AtisVoice.Voice = voice;
            return s;
        }

        // No Windows voices (e.g. non-Windows platform).
        var canOnlyTts = new FakeTtsService { VoiceList = [new() { Name = "Huge Harry", Id = "huge-harry" }] };
        var canOnlyBuilder = new AtisBuilder(null!, new FakeNavData(), canOnlyTts, new FakeMetarRepository(), null!);
        await Assert.ThrowsAsync<AtisBuilderException>(() =>
            canOnlyBuilder.BuildVoiceAtis(MakeStation("Huge Harry"), preset, 'A', metar, CancellationToken.None));
        Assert.Empty(canOnlyTts.Calls);

        // Windows voices present, but none is Chinese.
        var englishWinTts = new FakeTtsService
        {
            VoiceList =
            [
                new() { Name = "Huge Harry", Id = "huge-harry" },
                new() { Name = "Windows: Default", Id = "windows:default" },
                new() { Name = "Windows: Microsoft Zira Desktop", Id = "windows:zira" },
            ],
        };
        var englishWinBuilder = new AtisBuilder(null!, new FakeNavData(), englishWinTts, new FakeMetarRepository(), null!);
        await Assert.ThrowsAsync<AtisBuilderException>(() =>
            englishWinBuilder.BuildVoiceAtis(MakeStation("Huge Harry"), preset, 'A', metar, CancellationToken.None));
        await Assert.ThrowsAsync<AtisBuilderException>(() =>
            englishWinBuilder.BuildVoiceAtis(MakeStation("Windows: Default"), preset, 'A', metar, CancellationToken.None));
        Assert.Empty(englishWinTts.Calls);

        // Explicit English Windows voice keeps English on that voice while routing Chinese to Huihui.
        var mixedWinTts = new FakeTtsService
        {
            VoiceList =
            [
                new() { Name = "Windows: Microsoft Huihui Desktop", Id = "windows:huihui" },
                new() { Name = "Windows: Microsoft David Desktop", Id = "windows:david" },
            ],
        };
        var mixedWinBuilder = new AtisBuilder(null!, new FakeNavData(), mixedWinTts, new FakeMetarRepository(), null!);
        await mixedWinBuilder.BuildVoiceAtis(MakeStation("Windows: Microsoft David Desktop"), preset, 'A', metar, CancellationToken.None);
        Assert.Equal("Windows: Microsoft Huihui Desktop", mixedWinTts.Calls[0].Voice);
        Assert.Equal("Windows: Microsoft David Desktop", mixedWinTts.Calls[1].Voice);

        // WAV voice pack mode rejects bilingual stations explicitly.
        await Assert.ThrowsAsync<AtisBuilderException>(() =>
            mixedWinBuilder.BuildVoiceAtis(MakeStation("Huge Harry", useWavPack: true), preset, 'A', metar, CancellationToken.None));
    }

    [Fact]
    public async Task EnglishOnlyStation_PreservesWindUnitClosingSpacingAndMultilineFormat()
    {
        var station = new AtisStation { Identifier = "KJFK", Name = "Kennedy", UseChineseAtis = false };
        station.AtisVoice.UseTextToSpeech = false;
        station.AtisFormat.ClosingStatement.AutoIncludeClosingStatement = true;
        station.AtisFormat.ClosingStatement.Template.Text = "ADVS INFO {letter}.";

        var metar = new MetarDecoder().ParseNotStrict("KJFK 011651Z 25009KT 10SM CLR 20/10 A3000");
        var windNode = new SurfaceWindNode { Station = station };
        Assert.Equal("Knot", windNode.ParseTextVariables(metar.SurfaceWind!, "{wind_unit}"));

        var preset = new AtisPreset { Name = "P", Template = "[FACILITY]." };
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);
        var text = await builder.BuildTextAtis(station, preset, 'A', metar, CancellationToken.None);
        Assert.Equal("KJFK.ADVS INFO A.", text);

        var longLine = string.Join(' ', Enumerable.Repeat("INFORMATION", 8));
        var multiline = $"{longLine}\nSECOND LINE";
        Assert.Equal([longLine, "SECOND LINE"], NetworkConnection.FormatAtisText(multiline));
    }

    [AvaloniaFact]
    public void GeneralConfigAndSandbox_PreserveCanTtsVoiceRejectWavPackAndKeepAutoTranslateSafe()
    {
        var station = new AtisStation { Identifier = "ZBAA", Name = "Beijing", Frequency = 127600000 };
        station.AtisVoice.UseTextToSpeech = true;
        station.AtisVoice.Voice = "Huge Harry";

        var raised = false;
        station.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AtisStation.UseChineseAtis))
                raised = true;
        };

        var general = new GeneralConfigViewModel(new FakeSessionManager(), null!)
        {
            AvailableVoices =
            [
                new() { Name = "Huge Harry", Id = "huge-harry" },
                new() { Name = "Windows: Microsoft Huihui Desktop", Id = "windows:huihui" },
            ],
        };
        general.AtisStationChanged.Execute(station).Subscribe();
        general.UseChineseAtis = true;
        Assert.Equal("Huge Harry", general.TextToSpeechVoice);

        general.UseWavPack = true;
        general.ApplyConfig(out var hasErrors);
        Assert.True(hasErrors);
        Assert.False(station.UseChineseAtis);
        Assert.False(raised);

        station.UseChineseAtis = true;
        Assert.True(raised);

        var preset = new AtisPreset { Name = "P", AirportConditions = "手写中文", Notams = "手写通告" };
        var sandbox = new SandboxViewModel(null!, null!, new FakeMetarRepository(), null!, new FakeSessionManager(), null!)
        {
            SelectedStation = station,
            SelectedPreset = preset,
        };
        Assert.False(sandbox.AutoTranslateAirportConditions);
        Assert.False(sandbox.AutoTranslateNotams);

        sandbox.AutoTranslateAirportConditions = true;
        sandbox.AutoTranslateNotams = true;
        sandbox.AirportConditionsTextDocument!.Text = "手写中文";
        sandbox.EnglishAirportConditionsTextDocument!.Text = "UNRECOGNIZED ENGLISH TEXT";
        sandbox.OnEnglishAirportConditionsEdited();
        Assert.Equal("手写中文", sandbox.AirportConditionsTextDocument.Text);

        sandbox.NotamsTextDocument!.Text = "手写通告";
        sandbox.EnglishNotamsTextDocument!.Text = "UNRECOGNIZED ENGLISH NOTAM";
        sandbox.OnEnglishNotamsEdited();
        Assert.Equal("手写通告", sandbox.NotamsTextDocument.Text);
    }

    [Fact]
    public async Task BilingualAtis_TranslatesChineseStaticDefinitionsEmbeddedUtcTimeAndFeetRvr()
    {
        var station = new AtisStation { Identifier = "ZBAA", Name = "北京首都国际机场" };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = false;
        station.AirportConditionDefinitions.Add(new StaticDefinition("跑道36L关闭", 1, enabled: true));
        station.NotamDefinitions.Add(new StaticDefinition("目视进近正在实施。", 1, enabled: true));

        var preset = new AtisPreset
        {
            Name = "综合",
            Template = "[FACILITY] INFO [ATIS_CODE]. [ARPT_COND]. [WX]. [NOTAMS]",
            ChineseTemplate = "[FACILITY]情报通播[ATIS_CODE]。[ARPT_COND]。[WX]。[NOTAMS]。",
            Notams = "预计1200Z恢复。",
            EnglishAirportConditions = "RWY 36R IN USE",
            EnglishNotams = "EXPECTED RESUME 1200Z",
        };
        var metar = new MetarDecoder().ParseNotStrict(
            "ZBAA 091500Z 18004MPS 0800 R27/1200FT R28/M0600FT R29/1000V2000FT 10/02 Q1018");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        var voiceParts = (await builder.BuildVoiceAtis(station, preset, 'A', metar, CancellationToken.None)).SpokenText!.Split("\n\n");
        var textParts = (await builder.BuildTextAtis(station, preset, 'A', metar, CancellationToken.None))!.Split('\n');

        // Original Chinese static definitions stay unmodified.
        Assert.Equal("跑道36L关闭", station.AirportConditionDefinitions[0].Text);
        Assert.Equal("目视进近正在实施。", station.NotamDefinitions[0].Text);

        // Companion English translates Chinese static definitions even when English free-text overrides exist.
        Assert.Contains("RUNWAY 36L CLOSED", textParts[1]);
        Assert.Contains("VISUAL APPROACH IN PROGRESS.", textParts[1]);

        // Embedded UTC time adjacent to Chinese text expands Z -> UTC.
        Assert.Contains("预计幺两洞洞UTC恢复。", voiceParts[0]);

        // RVR reported in feet uses 英尺 consistently across plain, bounded, and variable phrases.
        Assert.Contains("跑道两拐跑道视程一千二百英尺", voiceParts[0]);
        Assert.Contains("跑道两八跑道视程小于六百英尺", voiceParts[0]);
        Assert.Contains("跑道两九跑道视程变化于一千英尺到两千英尺", voiceParts[0]);
        Assert.DoesNotContain("米", voiceParts[0].Split("跑道两拐")[1].Split("。")[0]);
    }

    [AvaloniaFact]
    public async Task BilingualEnglishVoice_UsesExplicitSelectionSavesAndResetsAcrossStations()
    {
        var tts = new FakeTtsService
        {
            VoiceList =
            [
                new VoiceMetaData { Name = "Huge Harry", Id = "huge-harry" },
                new VoiceMetaData { Name = "Windows: Microsoft Huihui Desktop", Id = "windows:huihui" },
                new VoiceMetaData { Name = "Windows: Microsoft David Desktop", Id = "windows:david" },
            ],
        };

        var station = new AtisStation { Identifier = "ZBAA", Name = "北京首都国际机场", Frequency = 127600000 };
        var other = new AtisStation { Identifier = "ZSPD", Name = "上海浦东国际机场", Frequency = 127850000 };
        var general = new GeneralConfigViewModel(new FakeSessionManager(), null!)
        {
            AvailableVoices = new(tts.VoiceList),
        };
        general.AtisStationChanged.Execute(station).Subscribe();
        Assert.Equal("Text to Speech", general.TextToSpeechLabel);

        general.UseChineseAtis = true;
        Assert.Equal("中文 TTS 引擎", general.TextToSpeechLabel);
        general.TextToSpeechVoice = "Windows: Microsoft Huihui Desktop";
        general.EnglishTextToSpeechVoice = "Huge Harry";
        general.ApplyConfig(out var hasErrors);
        Assert.False(hasErrors);
        Assert.Equal("Huge Harry", station.AtisVoice.EnglishVoice);

        var roundTrip = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(station, SourceGenerationContext.NewDefault.AtisStation),
            SourceGenerationContext.NewDefault.AtisStation)!;
        Assert.Equal("Huge Harry", roundTrip.AtisVoice.EnglishVoice);
        Assert.DoesNotContain("englishVoice", JsonSerializer.Serialize(other, SourceGenerationContext.NewDefault.AtisStation));

        var builder = new AtisBuilder(null!, new FakeNavData(), tts, new FakeMetarRepository(), null!);
        var preset = new AtisPreset { Name = "综合", Template = ChineseAtisFormat.DefaultPresetTemplate };
        var metar = new MetarDecoder().ParseNotStrict("ZBAA 091500Z 18004MPS CAVOK 10/02 Q1018");
        await builder.BuildVoiceAtis(roundTrip, preset, 'A', metar, CancellationToken.None);
        Assert.Equal("Windows: Microsoft Huihui Desktop", tts.Calls[0].Voice);
        Assert.Equal("Huge Harry", tts.Calls[1].Voice);

        // Switching to a station without an explicit English voice resets to the selectable automatic option.
        general.AtisStationChanged.Execute(other).Subscribe();
        Assert.Equal(GeneralConfigViewModel.AutoEnglishVoiceOption, general.EnglishTextToSpeechVoice);
        Assert.Equal(GeneralConfigViewModel.AutoEnglishVoiceOption, general.EnglishAvailableVoices[0].Name);

        // Reloading the saved station, ignoring a transient null, then choosing automatic clears EnglishVoice and tracks the change.
        general.AtisStationChanged.Execute(station).Subscribe();
        general.EnglishTextToSpeechVoice = null;
        Assert.Equal("Huge Harry", general.EnglishTextToSpeechVoice);
        general.EnglishTextToSpeechVoice = GeneralConfigViewModel.AutoEnglishVoiceOption;
        Assert.True(general.ApplyConfig(out hasErrors));
        Assert.False(hasErrors);
        Assert.Null(station.AtisVoice.EnglishVoice);

        tts.Calls.Clear();
        await builder.BuildVoiceAtis(station, preset, 'A', metar, CancellationToken.None);
        Assert.Equal("Windows: Microsoft Huihui Desktop", tts.Calls[0].Voice);
        Assert.Equal("Windows: Microsoft David Desktop", tts.Calls[1].Voice);
    }

    [Fact]
    public async Task ChineseVoiceAtis_ReplacesSlashWithSpaceWhilePreservingText()
    {
        var station = new AtisStation { Identifier = "ZBHH", Name = "呼和浩特白塔国际机场" };
        ChineseAtisFormat.ApplyTo(station);
        station.AtisVoice.UseTextToSpeech = false;

        var preset = new AtisPreset
        {
            Name = "RWY 26",
            ChineseTemplate = "[FACILITY]，预期ILS/DME进近，备用VOR/DME进近，跑道08/26。",
        };
        var metar = new MetarDecoder().ParseNotStrict("ZBHH 101000Z VRB01MPS CAVOK 03/M08 Q1010");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        var zhVoice = (await builder.BuildVoiceAtis(station, preset, 'K', metar, CancellationToken.None)).SpokenText!.Split("\n\n")[0];
        var zhText = (await builder.BuildTextAtis(station, preset, 'K', metar, CancellationToken.None))!.Split('\n')[0];

        Assert.Contains("预期ILS DME进近，备用VOR DME进近，跑道洞八、两六。", zhVoice);
        Assert.DoesNotContain("/", zhVoice);
        Assert.Contains("预期ILS/DME进近，备用VOR/DME进近，跑道08/26。", zhText);
    }

    [Theory]
    [InlineData("跑道18L，18R关闭。", "RUNWAYS 18L AND 18R CLOSED.")]
    [InlineData("使用跑道36L,36R,01。", "RUNWAYS 36L, 36R AND 01 IN USE.")]
    [InlineData("使用跑道36L，36R跑道关闭。", "RUNWAY 36L IN USE, RUNWAY 36R CLOSED.")]
    [InlineData("预期ILS进近跑道36L，修正海压1018，跑道01关闭。", "EXPECT ILS APPROACH RUNWAY 36L, QNH 1018, RUNWAY 01 CLOSED.")]
    public void AirportConditionsTranslator_HandlesCommaSeparatedRunwayLists(string zh, string en)
    {
        Assert.Equal(en, AirportConditionsTranslator.TranslateToEnglish(zh));
    }

    [Fact]
    public async Task ChineseTextAtis_RendersUndeterminedVerticalVisibility()
    {
        var station = new AtisStation { Identifier = "ZBAA", Name = "北京", AtisType = AtisType.Combined };
        ChineseAtisFormat.ApplyTo(station);
        var preset = new AtisPreset { ChineseTemplate = ChineseAtisFormat.DefaultPresetTemplate, Template = "[WX]" };
        var metar = new MetarDecoder().ParseNotStrict("ZBAA 101000Z 00000MPS 0200 FG VV/// M03/M03 Q1010 NOSIG");
        var builder = new AtisBuilder(null!, new FakeNavData(), null!, new FakeMetarRepository(), null!);

        var text = (await builder.BuildTextAtis(station, preset, 'K', metar, CancellationToken.None))!;

        Assert.Contains("垂直能见度未测。", text);
        Assert.DoesNotContain("{", text);
    }

    [AvaloniaFact]
    public void Sandbox_ReloadsEnglishTextWhenPresetChangesWhileBilingualIsOff()
    {
        var station = new AtisStation { Identifier = "ZBAA", Name = "Beijing", UseChineseAtis = true };
        var first = new AtisPreset { Name = "A", EnglishAirportConditions = "FIRST AC", EnglishNotams = "FIRST NOTAM" };
        var second = new AtisPreset { Name = "B", EnglishAirportConditions = "SECOND AC", EnglishNotams = "SECOND NOTAM" };
        var sandbox = new SandboxViewModel(null!, null!, new FakeMetarRepository(), null!, new FakeSessionManager(), null!)
        {
            SelectedStation = station,
            DialogOwner = new FakeDialogOwner(),
        };

        sandbox.SelectedPresetChangedCommand.Execute(first).Subscribe();
        Assert.Equal("FIRST AC", sandbox.EnglishAirportConditionsTextDocument!.Text);

        station.UseChineseAtis = false;
        sandbox.SelectedPresetChangedCommand.Execute(second).Subscribe();
        station.UseChineseAtis = true;
        sandbox.NotifyUseChineseAtisChanged();

        Assert.Equal("SECOND AC", sandbox.EnglishAirportConditionsTextDocument!.Text);
        Assert.Equal("SECOND NOTAM", sandbox.EnglishNotamsTextDocument!.Text);
    }

    private sealed class FakeDialogOwner : CanAtis.Ui.IDialogOwner;

    private sealed class FakeTtsService : ITextToSpeechService
    {
        private int _callIndex;

        public List<VoiceMetaData> VoiceList { get; init; } = [];
        public IReadOnlyDictionary<string, string> BuiltInContractions { get; } = new Dictionary<string, string>();
        public List<(string Text, string? Voice)> Calls { get; } = [];

        public Task Initialize() => Task.CompletedTask;

        public Task<byte[]?> RequestAudio(string text, AtisStation station, char atisLetter, CancellationToken cancellationToken)
        {
            Calls.Add((text, station.AtisVoice.Voice));
            var pcm = _callIndex++ == 0 ? new byte[] { 1, 2, 3, 4 } : new byte[] { 5, 6, 7, 8 };
            return Task.FromResult<byte[]?>(pcm);
        }
    }

    private sealed class FakeNavData : INavDataRepository
    {
        public Task Initialize() => Task.CompletedTask;
        public Task CheckForUpdates() => Task.CompletedTask;
        public Airport? GetAirport(string id) => new() { Id = id, Name = $"{id} INTERNATIONAL AIRPORT" };
        public Navaid? GetNavaid(string id) => null;
    }

    private sealed class FakeMetarRepository : IMetarRepository
    {
        public Task<DecodedMetar?> GetMetar(string station, bool monitor = false, bool triggerMessageBus = true,
            string? customUrl = null) => Task.FromResult<DecodedMetar?>(null);
        public void RemoveMetar(string station) { }
    }

    private sealed class FakeSessionManager : ISessionManager
    {
        public Profile? CurrentProfile => null;
        public void Run() { }
        public Task StartSession(string profileId) => Task.CompletedTask;
        public void EndSession() { }
        public Task ChangeProfile(string profileId) => Task.CompletedTask;
    }
}
