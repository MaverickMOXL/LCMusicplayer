透明五格卷轴音乐栏 / A transparent five-slot scroll music bar

**请点开对应语言查看完整说明 · Expand the version you need below**

**仓库链接 - GitHub link**
https://github.com/MaverickMOXL/LCMusicplayer

---

<details>
<summary>中文 / Chinese</summary>

屏幕上方一条透明的五格卷轴音乐栏：滚一滚选歌，动作键自己绑。

本模组由本人前作 LethalVoiceHotkey 延续而来（同一作者的原创作品），按本模组的定位重写并精简——只保留「歌单卷轴 + 主题配色」这一件事。五套主题配色 **Aurora / Classic / Sakura / Mint / Obsidian** 原封不动保留，色值一个没动，并与前作同步补齐 **Deep Dark / Darcula / Unreal** 三套（现共八套）；按键交给 **LethalCompany_InputUtils** 管，出厂一个键都不占；主题色交给 **LethalConfig** 管。Dock 栏背景是透明的，开着照样能看清游戏画面。

> 本模组是纯本地播放器：音乐只在你的机器里响，不影响麦克风，也不发给房间里的其他玩家。

---

## 目录

- [快速上手](#快速上手)
- [功能一览](#功能一览)
- [按键与操作](#按键与操作)
- [配置项](#配置项)
- [常见问题](#常见问题)
- [从源码构建](#从源码构建)
- [原创与来源](#原创与来源)
- [开发方式与测试](#开发方式与测试)
- [许可](#许可)

---

## 快速上手

1. 确认游戏目录下已有 BepInEx 5（`Lethal Company/BepInEx/`）。
2. 把压缩包里的 `maverickmoxl.LCMusicplayer.dll` 复制到 `Lethal Company/BepInEx/plugins/`。
   > 提示：安装包里除了 DLL 还有 `manifest.json`、`LICENSE`、`icon.png` 和 `README.md`，一并放进去即可。
3. 别漏了 **LethalCompany_InputUtils** —— 本模组的按键全靠它注册，缺了它在游戏里没有任何键能呼出 Dock。
4. 进游戏，去「设置 → 按键绑定 → LCMusicplayer」给「打开/收起 Dock / Toggle dock」绑一个键，按一下看看 Dock 有没有弹出来。
5. 把 `.ogg` / `.wav` / `.mp3` 丢进插件目录下的 `Music/` 文件夹（或自己在配置里指定别的绝对路径），再打开一次 Dock 就能听到歌了。

---

## 功能一览

### 歌单与曲库

| 能力 | 说明 |
| --- | --- |
| 文件夹即歌单 | 根目录下每个一级子文件夹自动成为一个歌单，歌单名就是文件夹名；直接丢在根目录里的音频归到「根目录」一档 |
| 三种格式 | `.ogg` / `.wav` / `.mp3`，Unity 引擎能解的都覆盖到；不支持的格式（如 `.flac`、`.m4a`）即使放进去了也不会出现 —— 这是引擎限制，不是漏扫 |
| 自动排序 | 歌单内按文件名排序（忽略大小写），用 `01 - xxx` 这种命名可以自己排顺序 |
| 去重保护 | 同一首被重复扫到只算一次（按完整路径判重） |
| 打开时重扫 | 「打开时重新扫描」开启时，往文件夹里丢新歌不用重启游戏，下次打开就是新的 |
| 坏路径容错 | 没权限或被占用的路径会被跳过，不会拖崩游戏 |

### 播放控制

| 能力 | 说明 |
| --- | --- |
| 全局播放热键 | 上一首 / 下一首 / 播放暂停不看 Dock 开没开：面板收着也能切歌、暂停，只有「打开 / 收起」这一项管面板 |
| 同曲续播 | 已经放着的那首再按一次是从当前位置继续，不会从头再来 |
| 自动下一首 | 默认开启；关掉之后一曲放完就停 |
| 切歌模式四档 | 单曲播放 / 单曲循环 / 随机播放 / 顺序播放，可用「切换切歌模式」热键循环切，也能直接在配置里改 |
| 切歌模式提示卡 | 模式一变就弹卡片告诉玩家现在是哪一档，不用回头翻配置面板 |
| 单曲播放 | 放完不重播、也不接下一首，就算「自动下一首」开着也照停不误 |
| 随机模式手动切歌 | 随机播放时按上一首 / 下一首不再走列表顺序，而是从全部曲目里随手挑一首（不会重复当前这首） |
| 实时音量 | 配置里改音量立刻生效，默认 0.35，不会压过游戏音效 |
| 淡入淡出 | 开播淡入、结尾淡出避免硬切的「啪」声，时长默认 3 秒可改，调成极小值等于关掉 |
| 进度条 | 顶栏底边有一条细进度条跟着播放在走 |
| 解码缓存 | 最近三首解好的音频留在内存里，来回切歌不再重新解码 |
| 退出即停 | 关游戏或卸载时会主动停掉音频，不留幽灵音轨 |

### 封面卡片

每开始播放一首曲子（热键切歌、滚轮选歌、自动下一首、随机切歌、重播都算），右上角就会滑出一张卡，跟 Dock 开没开无关：

- 左边封面、右边第一行歌名、第二行作者，宽度随文字长度自适应，太长补省略号。
- 从右侧滑入并渐显，停留约 4 秒后渐隐滑出；游戏按 Esc 暂停时也正常退场，不会钉在屏幕上。
- 圆角九宫格底板、封面背后带主题色柔光与描边、图文之间有竖分隔线、顶部渐变强调条、底部剩余时间条。
- 「外观 / 正在播放卡片大小比例」可调 0.5 ~ 2.5，实际大小还会跟着屏幕分辨率自动缩放，不是拉伸图片。
- 元数据优先读音频内嵌标签（mp3 的 ID3v2、ogg 的 Vorbis Comment），读不到就用文件名兜底，作者缺失写「未知作者」。
- 封面优先读内嵌图；其次找同名图片；再找 `cover` / `folder` / `album` / `coverart` 这类常见文件名；都没有则显示音符占位符。
- 读盘和标签解析全在后台线程，解码回主线程，最近 8 首封面留在内存里重复利用。
- **切歌模式提示**：切歌模式一变（热键循环切，或在配置里直接改下拉框），同一张卡片会弹出来告诉你现在是哪一档——左边一个模式符号，第一行模式名，第二行一句说明；没有封面可用的提示同样共用这套样式与动画。

> 本模组的卡片功能由私人模组 MoreGameplayDLCinfo 融合而来（已通过原作者许可），感谢原作者授权。

### 歌词显示

需要同时装上并启用 **Lyriclib** 才会生效：

- 当前句 + 下一句会显示在 Dock 底部歌词带上，并同步推给 Lyriclib 自己的 HUD 一起展示。
- 切换曲目或暂停超过配置的等待秒数后，歌词会自动渐隐收起，再次播放才重新淡出。
- 找不到歌词时会有对应提示（例如「歌词：××× 没有同名 .lrc 歌词」、「歌词：未检测到已启用的 Lyriclib」等），方便排查。

### 主题配色

| 主题 | id | 中文名 | 气质 |
| --- | --- | --- | --- |
| Aurora | `aurora` | 极光蓝 | 冷蓝青渐变感，干净、默认、最不容易出错 |
| Classic | `classic` | 经典金 | 深棕底 + 金色描边，最接近原版 Lethal Company 的工业复古味 |
| Sakura | `sakura` | 樱花红 | 粉红柔光，浅色系里最讨喜的一档 |
| Mint | `mint` | 薄荷青 | 青绿清爽，长时间看不累 |
| Obsidian | `obsidian` | 黑曜石 | 近黑底 + 银灰描边，最沉稳，适合夜间和暗场景 |
| DeepDark | `deepdark` | 深空黑 | 中性灰底 + 冰蓝点缀，几乎没有色相，八套里最平最素的一档 |
| Darcula | `darcula` | 达尔库拉 | 暖石墨面板 + 经典蓝与琥珀，像在 JetBrains 编辑器里听歌 |
| Unreal | `unreal` | 虚幻蓝 | 蓝黑底 + 电光青，圆角外壳配雪层质感，最抓眼的一套 |

改主题的两种方式任选一种（都是同一处配置，改完全场景生效）：

1. Dock 右上角点开主题下拉菜单，选「极光蓝 / Aurora」这种双语文案那一项；
2. 装了 LethalConfig 的话，在游戏内设置面板的「外观 → 主题色」里直接下拉选；
   没装 LethalConfig 就手改 `BepInEx/config/maverickmoxl.LCMusicplayer.cfg` 的 `[外观] 主题色`。

填错或留空会自动回落到 Aurora。**换主题不需要占键**。

---

## 按键与操作

五个动作全部由 **LethalCompany_InputUtils** 管理，位置在游戏「设置 → 按键绑定 → LCMusicplayer」，出厂全部未绑定。

| 动作（绑定界面里的名字） | 作用 |
| --- | --- |
| 打开/收起 Dock / Toggle dock | 开关顶部 Dock（只管面板本身，不负责切歌） |
| 上一首 / Previous track | 切到前一首并开播；随机模式下改成随机挑一首；Dock 收着也生效 |
| 下一首 / Next track | 切到后一首并开播；随机模式下改成随机挑一首；Dock 收着也生效 |
| 播放/暂停 / Play pause | Dock 开着作用于选中项，收着就是暂停 / 继续当前曲目，没有在播就播当前选中项 |
| 切换切歌模式 / Cycle play mode | 单曲播放 → 单曲循环 → 随机播放 → 顺序播放 循环切 |

固定操作（不占热键）：

| 操作 | 作用 |
| --- | --- |
| 鼠标滚轮 | Dock 打开时上下翻歌 |
| 鼠标左键点右上角胶囊 | 展开 / 收起主题下拉菜单 |
| 鼠标左键点菜单某一项 | 切到那套主题 |

---

## 配置项

配置文件位置：`Lethal Company/BepInEx/config/maverickmoxl.LCMusicplayer.cfg`

| 分区 | 键 | 默认值 | 说明 |
| --- | --- | --- | --- |
| 通用 | 语言 | `Auto` | `Auto` 跟随系统语言 / `Chinese` 简体中文 / `English`；改完重开游戏生效 |
| 播放 | 音量 | `0.35` | 0 到 1，改完立即生效 |
| 播放 | 自动下一首 | `true` | 一曲放完是否接着放下一首 |
| 播放 | 切歌模式 | `Sequential` | `PlayOnce` / `RepeatOne` / `Shuffle` / `Sequential` |
| 播放 | 切歌渐入渐出 | `true` | 开播淡入、结尾淡出，关掉就是直接硬切 |
| 播放 | 渐入渐出时长（秒） | `3` | 开头淡入、结尾淡出各占多少秒 |
| 外观 | 主题色 | `Aurora` | `Aurora` / `Classic` / `Sakura` / `Mint` / `Obsidian` / `DeepDark` / `Darcula` / `Unreal` |
| 外观 | 正在播放卡片大小比例 | `1` | 0.5 ~ 2.5，大屏看不清调大，嫌挡视线调小 |
| 曲库 | 音乐文件夹 | 空 | 留空 = 使用插件目录下 `LCMusicplayer/Music`；也可填绝对路径（支持环境变量展开） |
| 曲库 | 打开时重新扫描 | `true` | 每次打开 Dock 重读文件夹，新歌免重启 |
| 曲库 | 额外曲目文件夹 | 空 | 留空 = 不启用；填入一个或多个绝对路径即可将外部音频目录加入播放列表（详见下方“多文件夹填写方法”） |
| 歌词 | 暂停后自动收起歌词的等待秒数 | `5` | 停这么久之后歌词自动消失，填 0 表示从不收起 |

> 所有配置项的分组名、名称与说明都会跟着「通用 → 语言」切换中英文：英文模式下 cfg 里写的是 `[Playback] Volume`，中文模式下是 `[播放] 音量`；从 0.1.8 升级上来时会自动把旧中文键里的值搬过来，不用重填。`General → Language` 这一项本身键名固定（它要是跟着变，重启就读回 `Auto` 了）。**按键不在这里**，全部在游戏「设置 → 按键绑定 → LCMusicplayer」里改。装了 LethalConfig 就是图形化的下拉 / 勾选，没装手改 cfg 也一样生效。

### 额外曲目文件夹 · 多文件夹填写方法

本模组支持从插件目录外的任意绝对路径读取音频，且可同时指定多个目录。多个路径之间用以下字符分隔：**换行符、回车符、英文分号 `;`、竖线 `|`**。同一行内写即可，例如

```
D:/Music/Extra1;D:/Music/Extra2;E:/LethalSongs
```

也可按行写或多用竖线混合写，如

```
D:/Music/Extra1|
D:/Music/Extra2|E:/LethalSongs
```

注意：引擎解析时会去掉首尾空格与双引号、空白项会被丢弃。**不要使用中文分号 `；`、英文逗号 `,` 或中文逗号 `，`**，它们不会被识别为分隔符。想确认某个路径是否生效，可以在游戏内查看当前使用的曲库路径。

---

## 常见问题

**Q：按什么都没反应，Dock 打不开？**
A：两种可能：① 还没绑键 —— 出厂默认全未绑定，去「设置 → 按键绑定 → LCMusicplayer」给「打开/收起 Dock / Toggle dock」绑一个；② 没装 LethalCompany_InputUtils，看 BepInEx 日志里有没有 `未检测到 LethalCompany_InputUtils` 这条警告，有就补装。另外确认日志里有 `LCMusicplayer x.y.z 已加载` 这行，没有说明 DLL 根本没被加载（路径放错或被其他模组管理器覆盖了）。

**Q：Dock 出来了，但列表是空的？**
A：三种可能：① 文件夹是空的；② 音频格式不是 `.ogg/.wav/.mp3`；③ 「音乐文件夹」指向了一个不存在的路径。界面上会直接显示当前用的曲库路径，对着看就行。

**Q：中文歌名显示成方块？**
A：模组会尝试读取音频内嵌的作者信息并配合系统字体渲染。如果全是方块，通常是因为系统缺少中文字体，装一个「微软雅黑」或「Noto Sans SC」即可。

**Q：会不会影响帧数？**
A：Dock 收起时只有一次空判断，几乎零开销；打开时是 IMGUI 绘制的几个矩形和文字，纹理在换主题时一次性生成并缓存，没有逐帧分配。

**Q：和 LethalVoiceHotkey 冲突吗？**
A：不冲突。两者都只画自己的界面，用的是各自的命名空间和配置节。本模组出厂不绑任何键，不会跟它抢；万一你把两个绑到同一个键上，改其中某一个的绑定就行。

**Q：装 LethalConfig 是必须的吗？**
A：不是。它是软依赖 —— 装了能在游戏内图形化改配置，没装就手改 cfg 文件，功能完全一样。

**Q：卸载会留下什么？**
A：删掉 `BepInEx/plugins/maverickmoxl.LCMusicplayer.dll` 即可；配置文件和你的 `Music` 文件夹会留在原处，方便下次装回来接着听。想彻底清干净就把 `BepInEx/config/maverickmoxl.LCMusicplayer.cfg` 和 `BepInEx/plugins/LCMusicplayer/` 一起删掉。

**Q：如何一次加入多个音频文件夹？**
A：在「额外曲目文件夹」配置项中一次性填入多个绝对路径，用 **换行、回车、英文分号 `;` 或竖线 `|`** 中的任意一种隔开即可（例如 `D:/Extra1;D:/Extra2;E:/Songs`）。解析时会忽略首尾空格与引号、自动过滤空项。请不要使用中文分号 `；`、逗号 `,` 或中文逗号 `，`，它们不会被当作分隔符识别。如果只想临时测试某条路径，也可以单独开一个配置项只填那一条。

---

## 从源码构建

需要 .NET SDK 8 以上（本项目在 .NET 10 SDK 下验证通过）。

```bash
git clone <repo>
cd LCMusicplayer
dotnet build src/LCMusicplayer/LCMusicplayer.csproj -c Release
```

产物在 `artifacts/bin/LCMusicplayer/release/maverickmoxl.LCMusicplayer.dll`。

打包成 Thunderstore 包：

```bash
dotnet build src/LCMusicplayer/LCMusicplayer.csproj -c Release -p:PublishTS=true
```

游戏目录默认从 `Config.Build.user.props` 读取，没有这个文件也能编译（只是少了自动部署）。

---

## 原创与来源

- 本模组的全部代码由本人独立设计与实现：曲库扫描、解码播放、Dock 栏绘制、封面卡片、主题渲染、歌词对接、配置系统与中英文本地化都是从零编写的，没有复制、反编译或挪用其他模组与第三方库的源码。外部调用只有 BepInEx、LethalCompany_InputUtils、LethalConfig、Lyriclib 的公开接口，没有任何私有代码被搬运。
- 界面思路、配色方案与 Dock 布局来自本人前作 LethalVoiceHotkey（Thunderstore 搜同名模组即可），属于同一作者的延续开发，八套主题色值沿用前作设定。
- 右上角封面卡片的构图思路源自本人此前使用的私人模组 MoreGameplayDLCinfo，是在取得原作者明确许可与授权之后，参考其构图思路独立实现的，不是未授权搬运，也不含对方的核心逻辑代码。
- 音频标签解析（ID3v2 / Vorbis Comment）是手写字节级解析，刻意不依赖 TagLib 一类的第三方标签库，玩家不需要为此多装一个依赖。

## 开发方式与测试

- 开发方式：本模组由人工主导完成，需求定义、交互取舍、代码审阅、实机调试与打包发布都由本人负责；AI（deepseek v4.1 flash）作为辅助工具参与部分代码草稿、文档整理和问题排查，所有产出都经过人工逐行核对与实机验证后才定稿。最终呈现给玩家的是人工与 AI 辅助共同完成、由人工定稿的本模组。
- 测试情况：自立项到今日，进行了大约 7-8 周的周期性测试。从 0.1.0 开始，每个版本都会在实机做回归：反复进出各类地图与设施、长时间挂着音乐不切歌、连续快速切歌与随机播放、封面与歌词同时高负载、和其他常用模组同场共存。0.1.x 各版本的修复条目基本都能对应到这些测试里实际撞见的问题。

---

## 许可

本模组采用 **MIT 协议**发布，协议全文见本模组包内附带的 `LICENSE` 文件。

---

## 鸣谢

- 本模组的界面思路、配色方案与 Dock 栏设计延续自本人前作 LethalVoiceHotkey（同一作者），属自有作品的延续开发；
- 封面卡片的构图思路来自私人模组 MoreGameplayDLCinfo，已事先取得原作者明确许可与授权，在此基础上独立实现，感谢授权；
- 感谢 BepInEx 与 Thunderstore社区。


</details>

---

<details>
<summary>English / 英文</summary>

A transparent five-slot scroll music bar at the top of your screen: roll to pick a song, bind action keys yourself.

This mod continues the author's earlier work LethalVoiceHotkey (same author, original work) and was rewritten and slimmed down for a single job: playing local audio as background music. All five original theme palettes (**Aurora / Classic / Sakura / Mint / Obsidian**) are kept exactly as they are with zero color changes, joined by **Deep Dark / Darcula / Unreal** from the same earlier mod — eight in total; keys are managed by **LethalCompany_InputUtils** and leave every key unbound out of the box; the theme color is controlled by **LethalConfig**. The Dock bar has no opaque backing so you can still see through the game world when it's open.

> This mod is a purely local player: music only plays on your own machine — it never touches your microphone or sends audio to other players in the room.

---

## Table of contents

- [Quick start](#quick-start)
- [Features](#features)
- [Keys and controls](#keys-and-controls)
- [Configuration](#configuration)
- [FAQ](#faq)
- [Building from source](#building-from-source)
- [Originality and sources](#originality-and-sources)
- [How it was built and tested](#how-it-was-built-and-tested)
- [License](#license)

---

## Quick start

1. Make sure you have BepInEx 5 in the game directory (`Lethal Company/BepInEx/`).
2. Copy `maverickmoxl.LCMusicplayer.dll` into `Lethal Company/BepInEx/plugins/`.
   > Tip: besides the DLL the archive also contains `manifest.json`, `LICENSE`, `icon.png`, and `README.md` — put them all together.
3. Don't forget **LethalCompany_InputUtils**. Without it none of this mod's controls will register inside the game.
4. In-game go to Settings -> Key Bindings -> LCMusicplayer and assign a key for "Open / Close Dock bar". Press it once and check whether the dock appears.
5. Drop `.ogg` / `.wav` / `.mp3` files into the plugin's `Music/` folder (or set any absolute path yourself), then reopen the dock and you'll hear them.

---

## Features

### Library and playlists

| Capability | Description |
| --- | --- |
| Folders become playlists | Every first-level subfolder under the root becomes its own playlist named after that folder; audio dropped directly in the root ends up in a "Root directory" playlist |
| Three formats | `.ogg` / `.wav` / `.mp3` — all formats Unity can decode are covered; unsupported ones such as `.flac` and `.m4a` simply won't show up even if placed there (engine limitation, not missing scans) |
| Auto sort | Sorted alphabetically by filename case-insensitively — use prefixes like `01 - xxx` to order things yourself |
| Duplicate guard | A track scanned twice counts as one (deduplicated by full path) |
| Rescan on open | When "rescan on open" is enabled, new files added after launch appear without restarting the game |
| Bad paths fail silently | Paths without permission or locked by another process get skipped instead of crashing the game |

### Playback controls

| Capability | Description |
| --- | --- |
| Global playback hotkeys | Previous / next / play-pause work regardless of whether the dock is open; only "open/close" governs the panel itself |
| Resume same track | Pressing play again while already playing resumes from where it left off rather than restarting |
| Auto skip ahead | Enabled by default; turn it off and each song stops at the end |
| Four play modes | Single-play / repeat-one / shuffle / sequential — cycle via hotkey or change directly in config |
| Single-play mode | Plays once then stays idle: no replay and no auto-skip, even if "auto skip ahead" is on |
| Manual skips in shuffle | While shuffling, previous/next don't follow list order but randomly pick an unrelated track instead |
| Live volume | Changes apply immediately; default volume is 0.35 which won't drown out game SFX |
| Fade-in/fade-out | Smooth transitions between tracks avoid hard clicks; default length 3 s adjustable down to effectively off |
| Progress bar | Thin progress line runs along the bottom edge showing current position |
| Decode cache | Last three decoded clips stay in memory so rapid skipping doesn't re-decode anything |
| Stop on exit | Audio halts cleanly when closing the game or uninstalling — no ghost channels left behind |

### Cover card

Every time a new track starts (hotkey skip, wheel selection, auto-next, random cutback, re-loop all count), a card slides in at the upper-right corner regardless of dock state:

- Left side shows cover art; right side lists title on row one and artist on row two, width adapts to text length and truncates with ellipsis when too long.
- Slides in from right with fade-in, lingers about four seconds, then fades and slides away; pressing Esc pauses normally without pinning the card on-screen.
- Rounded nine-grid base plate with soft glow behind the cover, vertical divider between image and text, gradient accent strip above, remaining-time indicator below.
- "Appearance / Now-playing card scale" accepts 0.5–2.5 and scales proportionally with resolution — images aren't stretched.
- Metadata reads embedded tags first (ID3v2 for mp3, Vorbis Comment for ogg); falls back to filename with author shown as "Unknown artist" when absent.
- Covers prefer embedded artwork, then same-name pictures beside the file, then common names like `cover`, `folder`, `album`, `coverart`; otherwise a note icon placeholder appears.
- Disk reading and tag parsing run off-main-thread with decoding back on main thread; up to eight covers cached per session to avoid repeated lookups.

> Card functionality originates from the private mod MoreGameplayDLCinfo and was integrated here with the original author's permission. Thank you!

### Lyrics display

Requires both installing and enabling **Lyriclib**:

- Current and next lines render on the dock's lyric band and sync to Lyriclib's own HUD simultaneously.
- Lyrics automatically hide when paused longer than the configured wait time and reappear on resume.
- Helpful hints appear when lyrics are unavailable (e.g., "no matching .lrc", "Lyriclib not detected").

### Theme colors

| Theme | id | English name | Vibe |
| --- | --- | --- | --- |
| Aurora | `aurora` | Polar Blue | Clean cyan-blue gradients, default, safest bet |
| Classic | `classic` | Vintage Gold | Dark brown with gold outlines, closest to classic LC industrial feel |
| Sakura | `sakura` | Cherry Red | Soft pink glow, sweetest light option |
| Mint | `mint` | Mint Green | Fresh teal-green easy on long sessions |
| Obsidian | `obsidian` | Black Obsidian | Near-black with silver strokes, calmest choice for night scenes |
| DeepDark | `deepdark` | Deep Dark | Neutral greys with an ice-blue accent, the flattest of the skins |
| Darcula | `darcula` | Darcula | Warm graphite panels with the JetBrains blue-and-amber pairing |
| Unreal | `unreal` | Unreal | Blue-black panels with an electric cyan accent, the showcase skin |

Two ways to change themes (both control the exact same setting):

1. Open the dropdown capsule in the dock's upper-right corner and select one of the bilingual entries like "Polar Blue / Aurora";
2. If LethalConfig is installed, choose directly in Game Settings -> Appearance -> Theme Color;
   Otherwise edit `[外观] 主题色` in `BepInEx/config/maverickmoxl.LCMusicplayer.cfg`.

Invalid or empty values gracefully fall back to Aurora. Changing themes costs no keybinds.

---

## Keys and controls

All five actions come from **LethalCompany_InputUtils**, located in Settings -> Key Bindings -> LCMusicplayer, and ship completely unbound.

| Action name (in bindings UI) | What it does |
| --- | --- |
| 打开/收起 Dock / Toggle dock | Toggles the panel itself (does not affect skipping) |
| 上一首 / Previous track | Skips back and plays; in shuffle picks a random alternative; works with dock closed |
| 下一首 / Next track | Skips forward and plays; in shuffle picks a random alternative; works with dock closed |
| 播放/暂停 / Play pause | With dock open acts on selected item; with dock closed pauses/resumes current track or plays selected item if nothing's active |
| 切换切歌模式 / Cycle play mode | Cycles single-play -> repeat-one -> shuffle -> sequential |

Fixed mouse actions (consume no hotkeys):

| Action | What it does |
| --- | --- |
| Mouse wheel | Scrolls songs within the playlist when dock is open |
| Click the capsule top-right | Expands / collapses the theme menu |
| Click a menu item | Switches to that theme |

---

## Configuration

File location: `Lethal Company/BepInEx/config/maverickmoxl.LCMusicplayer.cfg`

| Section | Key | Default | Description |
| --- | --- | --- | --- |
| General | Language | `Auto` | `Auto` follows your system language / `Chinese` / `English`; restart the game to apply |
| Playback | Volume | `0.35` | Range 0–1, applies immediately |
| Playback | Auto next track | `true` | Whether to continue to the following track |
| Playback | Play mode | `Sequential` | `PlayOnce` / `RepeatOne` / `Shuffle` / `Sequential` |
| Playback | Fade transitions | `true` | Smooth fades across cuts; false means instant switching |
| Playback | Fade duration (seconds) | `3` | How many seconds fade-in/out last |
| Appearance | Theme color | `Aurora` | `Aurora` / `Classic` / `Sakura` / `Mint` / `Obsidian` / `DeepDark` / `Darcula` / `Unreal` |
| Appearance | Now-playing card scale | `1` | Range 0.5–2.5; increase for small screens, decrease if obstructing |
| Library | Music folder | empty | Empty = use `LCMusicplayer/Music` under plugins; absolute paths also accepted (environment variables expanded) |
| Library | Rescan on open | `true` | Re-reads folders whenever the dock opens so newly added files need no restart |
| Library | Extra music folders | empty | Leave blank to disable; enter absolute paths to include external audio directories into the library (see “How to specify multiple folders” below) |
| Lyrics | Hide lyrics after pause (seconds) | `5` | Lyrics automatically vanish after being paused this long; enter 0 to disable hiding |

> Config sections, entry names and descriptions all follow the General -> Language switch: in English the CFG holds `[Playback] Volume`, in Chinese `[播放] 音量`. Upgrading from 0.1.8 migrates the old Chinese keys automatically, so nothing has to be re-entered. The `General -> Language` entry itself keeps a fixed key, otherwise it would read back as `Auto` after a restart. Hotkeys live outside configuration entirely in Settings -> Key Bindings -> LCMusicplayer. When LethalConfig is installed they become GUI sliders/toggles; editing the CFG manually achieves identical results.

#### How to specify multiple folders

The mod supports reading audio from any absolute path outside the plugin directory, and you can point it at several directories at once. Separate paths with any of these characters: **newline, carriage return, semicolon `;`, pipe `|`**. You may put everything on one line, e.g.

```
D:/Music/Extra1;D:/Music/Extra2;E:/LethalSongs
```

Or mix pipes and newlines:

```
D:/Music/Extra1|
D:/Music/Extra2|E:/LethalSongs
```

The parser trims surrounding whitespace and double quotes automatically and drops empty entries. Do not use full-width semicolon `；`, comma `,`, or full-width comma `，` — none are recognised as separators. Check the current library path displayed in-game to confirm which directories are actually being used.

---

## FAQ

**Q: Nothing happens when I press my keys and the dock won't open?**
A: Two possibilities: ① you haven't bound any keys yet — defaults leave everything unbound, so go to Settings -> Key Bindings -> LCMusicplayer and assign one for opening/closing the dock; ② LethalCompany_InputUtils isn't installed. Check LogOutput.log for `未检测到 LethalCompany_InputUtils`. Also confirm the log contains `LCMusicplayer x.y.z loaded`; absence usually points to misplacement or overwriting by another manager.

**Q: The dock opens but the track list is empty?**
A: Check three things: empty folder, unsupported format, or the configured path pointing nowhere. The interface displays whichever library folder it's actually using so you can verify visually.

**Q: Chinese titles render as tofu boxes?**
A: Try rendering system fonts alongside embedded metadata. Missing Chinese fonts cause boxes — install Microsoft YaHei or Noto Sans SC.

**Q: Does it impact frame rate?**
A: Closing leaves behind a single null-check costing almost nothing; drawing uses IMGUI rectangles and text whose textures generate once per theme swap and stay cached. No per-frame allocations.

**Q: Will it conflict with LethalVoiceHotkey?**
A: No. Both draw their own interfaces using separate namespaces and config sections. Neither binds keys by default so nothing fights over inputs; should you ever map both to the same key just adjust one binding.

**Q: Is LethalConfig required?**
A: No. It's a soft dependency — install it for in-game GUI tweaking, or hand-edit the CFG for identical functionality either way.

**Q: What gets left behind on removal?**
A: Delete `BepInEx/plugins/maverickmoxl.LCMusicplayer.dll`. Your config file and Music folder remain untouched so reinstalling restores everything immediately. To fully clean up remove `BepInEx/config/maverickmoxl.LCMusicplayer.cfg` and `BepInEx/plugins/LCMusicplayer/` together.

**Q: How do I use more than one audio folder?**
A: Enter several absolute paths in the “Extra music folders” setting, separated by **newlines, carriage returns, semicolons (`;`) or pipes (`|`)** — pick whichever delimiter works best (e.g., `D:/Extra1;D:/Extra2;E:/Songs`). The parser strips outer whitespace and quotes and silently drops blanks. Full-width semicolons `；`, commas `,` and commas `，` are not treated as separators. If you only want to test a single path temporarily, just leave only that one there.

---

## Building from source

.NET SDK 8+ required (validated against .NET 10).

```bash
git clone <repo>
cd LCMusicplayer
dotnet build src/LCMusicplayer/LCMusicplayer.csproj -c Release
```

Output lands at `artifacts/bin/LCMusicplayer/release/maverickmoxl.LCMusicplayer.dll`.

Package for Thunderstore:

```bash
dotnet build src/LCMusicplayer/LCMusicplayer.csproj -c Release -p:PublishTS=true
```

Game directory paths come from `Config.Build.user.props` by default; omitting that file still compiles fine, losing only automatic deployment convenience.

---

## Originality and sources

- Every line of this mod is written independently by the author: library scanning, decoding and playback, dock bar drawing, cover card, theme rendering, lyrics bridge, configuration system and the Chinese/English localisation were all built from scratch. No source code from other mods or third-party libraries was copied, decompiled or repurposed. The only external calls are the public APIs of BepInEx, LethalCompany_InputUtils, LethalConfig and Lyriclib — no private code was moved over.
- The interface concept, palette scheme and dock layout come from the author's earlier mod LethalVoiceHotkey (search that name on Thunderstore) — a continuation by the same author, keeping the eight theme palettes from that earlier work.
- The corner cover-card composition originates from the author's own private mod MoreGameplayDLCinfo and was integrated only after explicit permission from its original author; it is not unauthorised reproduction and contains none of that mod's core logic.
- Audio tag parsing (ID3v2 / Vorbis Comment) is hand-written byte-level parsing, deliberately free of third-party tag libraries such as TagLib, so players never have to install an extra dependency.

## How it was built and tested

- Human-led development: requirements, interaction decisions, code review, in-game debugging and packaging are handled by the author. AI (deepseek v4.1 flash) was used as an assistant for parts of code drafting, documentation tidying and troubleshooting; everything was reviewed line by line and verified in game before being finalised. What players receive is this mod completed with human work plus AI assistance and finalised by a human.
- Testing: roughly 7–8 weeks of periodic testing from project start to today. Starting with 0.1.0, every build went through in-game regression runs: entering and leaving many maps and facilities, leaving music running for long sessions, rapid track switching and shuffle, heavy cover and lyric load at the same time, and coexisting with common mods alongside.

---

## License

This mod ships under the **MIT License**; the full terms are included as the `LICENSE` file inside this mod package.

---

## Acknowledgements

- Interface concept, palette scheme and Dock layout continue the author's earlier mod LethalVoiceHotkey (same author) — an evolution of the author's own work;
- The cover-card composition comes from the private mod MoreGameplayDLCinfo; explicit permission from its original author was obtained beforehand and the implementation here was written independently — thanks for the authorisation;
- Gratitude goes to BepInEx and the Thunderstore community for years of shared stumbles worth learning from.


</details>
