# Compatibility and test results / 测试范围

| Component | Reference environment |
| --- | --- |
| DEVOUR | Steam desktop, Windows x64, 6.0.37 |
| Unity | 2022.3.62f2, IL2CPP |
| BepInEx | Unity IL2CPP win-x64 6.0.0-be.794 |
| Development dependencies | DEVOUR Localization API and DEVOUR Mod Settings Menu with custom page support |

Protocol 4 requires the same protocol on the host and participating guests. Earlier versions do not exchange model IDs with this build.

Two players confirmed player avatar sharing in an earlier build. Offline tests cover model parsing and synchronization logic. The final build still needs the [live checklist](../TESTING.md), including mixed rooms, voice, monster overrides, captures and defeat scenes.

The native Humanoid pose binding depends on the Unity version. Recheck after updates. Standard materials can differ from MToon. Body proportions can affect hand placement. In first person, check interactions again if a third-person camera angle is misleading. VR and pets are unsupported. Five-vowel animation requires access to Dissonance's mono capture clip locally and individual playback sources remotely.

If an avatar is missing, check that both players have the same file, the host has the mod and the selection was equipped. For reports include the game build, loader version, host or guest role, scene and reproduction steps. Redact private information from warnings and errors.

协议第 4 版要求房主和参与同步的客机同时更新。旧版与此版本之间不会交换模型 ID。

早期版本已通过双人玩家模型同步实测。离线测试涵盖模型解析和同步逻辑。正式候选版仍需按[联机清单](../TESTING.md)复测混合房间、语音、怪物设置、被抓与战败演出。

游戏更新后需复查 Unity 原生姿态接口。材质和 MToon 可能有差异，不同身材可能导致手部错位。近距离交互可在「视角与渲染」关闭「第三人称」。不支持 VR 和宠物换装。五元音口型依赖 Dissonance 的本地单声道采集缓冲区和每位远程玩家独立的播放音源。

看不到队友模型时，先检查各端文件是否一致、房主是否装了模组、对方是否点击了「穿戴」。反馈时请附游戏和加载器版本、房主或客机身份、场景和复现步骤，先清除日志中的私人信息。
