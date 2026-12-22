# 常规设置

在配置窗口选择席位后打开 **General**。保存常规、预设、格式修改会使在线席位断开，以便重新生成一致的情报。

## 基本字段

| 字段 | 说明 |
| --- | --- |
| Frequency | VHF 频率，以 MHz 输入，例如 `127.800` |
| ATIS Type | Combined → `XXXX_ATIS`；Departure → `XXXX_D_ATIS`；Arrival → `XXXX_A_ATIS` |
| Code Range | 字母范围，可将离场设为 A–N、进场设为 M–Z |
| Text to Speech | 在线 CAN TTS 合成，或在 Windows 上选用 `Windows: ` 开头的本地 SAPI 离线语音（支持中文等系统已安装语言） |
| Voice Recorded | 人工录音 |
| Speech Rate | TTS 语速 120–240 WPM，步进 10，默认 180；不控制录音或 WAV 拼接 |
| WAV Voice Pack | 选择本地语音包拼接播报 |
| 中英双语 ATIS | 启用中国民航中英双语通播（先中文后英文）；已有席位切换时会弹窗确认是否替换/恢复格式 |
| Use decimal terminology | 小数点读作 DECIMAL，而不是 POINT |
| Randomize ATIS letter on connect | 在配置范围内随机选择初始字母；同步真实字母时忽略 |

原版 `Default` 音色类似 FAA D-ATIS，但该模型不随 CAN 客户端分发。语音服务状态见[FAQ](../../faq.md)。

## 中英双语 ATIS

新建席位时勾选 **中英双语 ATIS** 会套用符合 **MH/T 4034—2012** 通播顺序与 **MH/T 4014** 无线电通话用语的中文默认格式（`ChineseAtisFormat`，如 `0`/`1`/`2`/`7` 逐位读作 `洞`/`幺`/`两`/`拐`、`{1200}` 按整百/整千读作「一千二百」、中文气象解码等）。在已有席位上勾选或取消该选项并保存/应用时，会弹窗确认是否替换默认格式或恢复此前自动备份的原语言格式；选择「否」会保留当前格式设置。

- **播报顺序与传输**：始终先播报中文、再播报英文；合成语音两段之间自动插入 1 秒 48 kHz 单声道静音，FSD 文字以换行分隔并按 UTF-8 每行不超过 64 字符自动折行（纯英文多行文本保留原有换行）。
- **音色路由**：选择 `Windows: ` 本地中文语音时，中文半段使用该语音，英文半段自动选择系统已安装的 Windows 英文 SAPI 语音；选择 CAN TTS 语音时，勾选双语会保留该音色用于英文半段，中文半段自动切换至系统已安装的 Windows 中文 SAPI 语音。若未安装 Windows 中文 SAPI 语音、运行在非 Windows 平台，或选择了 WAV 语音包，将直接报错提示，不会回退到英文音色或把中文交给英文引擎。
- **配合使用**：在[预设与模板](presets.md)可分别编辑英文与中文模板；在[机场运行情况](../airport-conditions.md)、[航行通告](../notams.md)及[沙盒测试](sandbox.md)可通过标题栏按钮切换中英文、按需开启中→英单向自动翻译或手动触发双向翻译。

## IDS Endpoint

可填写兼容 IDS 的 HTTP 接口，客户端在更新时提交以下字段：

```json
{
  "facility": "ZGGG",
  "preset": "NORTH",
  "atisLetter": "L",
  "atisType": "combined",
  "airportConditions": "ILS APPROACH IN USE",
  "notams": "TWY A CLSD",
  "textAtis": "ZGGG ATIS INFO L ...",
  "timestamp": "2026-10-22T12:00:00Z",
  "version": "1.0.0"
}
```

`textAtis` 包含完整文字情报，运行情况和通告字段仅为自由文本。断开时发送空的预设、字母、运行情况、通告和正文以便清屏。

**CAN 差异**：原版 IDS 使用 Hub 签发令牌和 JWKS 验证。CAN 当前不提供相同签名链，不能将原版 JWKS 当作 CAN 身份凭据验证源；对接方应先确认实际请求认证行为。

## 自定义 METAR 来源

关闭配置后，在配置 JSON 对应 `stations` 项中添加：

```json
{
  "identifier": "ZGGG",
  "customMetarUrl": "https://example.com/metar/{icao}"
}
```

`{icao}` 被替换为机场代码；固定地址可不带占位符。服务需返回包含该机场 METAR / SPECI 的纯文本，多行时取首个匹配报文。失败时回退 CAN 默认数据源。删除字段或设为空可取消。

## 按字母轮换音色

在 `atisVoice` 中配置至少两项，名称需匹配服务提供的音色：

```json
{
  "atisVoice": {
    "useTextToSpeech": true,
    "voice": "Default",
    "alternatingVoices": ["US Male", "UK Female"]
  }
}
```

从字母范围起点按顺序循环；两项以上覆盖单选音色。删除该数组可取消轮换。当前实现对未知音色报错，不能假定自动回退 Default。该功能仍需可用 TTS 后端。

## 未录音自动断开

```json
{
  "atisVoice": {
    "useTextToSpeech": false,
    "disconnectIfUnrecorded": true
  }
}
```

人工录音席位上线后若 5 分钟内没有录音，会自动断开；只对录音模式生效，时间不可配置。删除字段或设为 false 可关闭。
