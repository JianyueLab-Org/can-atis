using System.Linq;
using System;
using System.Text.Json;
using CanAtis.Config;
using Xunit;

namespace CanAtis.Tests.Config;

public class ServerDirectoryTests
{
    [Fact]
    public void ParsesFsdAndAudioAndSkipsBadRows()
    {
        using var doc = JsonDocument.Parse("""
            {"status":200,"data":{
              "fsd":[
                {"kind":"fsd","name":"FSD","host":"fsd.ceruleanavi.net","port":6809,"location":"Tokyo, Japan"},
                {"kind":"fsd","name":"FSD - HZ","host":"hz.cn.fsd.ceruleanavi.net","port":6809,"location":"Hangzhou, China"},
                {"kind":"fsd","name":"dup","host":"fsd.ceruleanavi.net","port":6809},
                {"kind":"fsd","name":"web","host":"https://fsd.example","port":6809},
                {"kind":"fsd","name":"bad port","host":"x.example","port":70000},
                {"kind":"audio","name":"wrong kind","host":"y.example","port":6809}
              ],
              "audio":[{"kind":"audio","name":"BJ","host":"bj.cn.audio.ceruleanavi.net","port":64738}]
            }}
            """);

        var list = ServerDirectory.Parse(doc.RootElement);

        Assert.Equal(["fsd.ceruleanavi.net", "hz.cn.fsd.ceruleanavi.net"], list.Fsd.Select(s => s.Host));
        Assert.Equal("FSD - HZ · Hangzhou, China (hz.cn.fsd.ceruleanavi.net:6809)", list.Fsd[1].Label);
        var audio = Assert.Single(list.Audio);
        Assert.Equal(("bj.cn.audio.ceruleanavi.net", 64738, ""), (audio.Host, audio.Port, audio.Location));
    }

    [Theory]
    [InlineData("""{"status":500,"data":{}}""")]
    [InlineData("""{"status":200}""")]
    [InlineData("""[]""")]
    public void RejectsInvalidResponses(string json)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Throws<FormatException>(() => ServerDirectory.Parse(doc.RootElement));
    }
}
