# DEVOUR-VRMAvatarMod

[English](README.md) · [安装指南](docs/Play.txt) · [模型格式](docs/Models.md) · [测试范围](docs/Compatibility.md) · [更新日志](CHANGELOG.md) · [许可与来源](NOTICE.md)

**1.1.0 · 不含模型。** 请自行准备带贴图的 VRM 1.0 文件。加载器需另装。

在 Windows x64 桌面版 DEVOUR 中，用本地 VRM 1.0 模型替换角色。打开 **外观 → VRM** 试穿，进入地图后按 **F5** 切换视角。

## 面部动画

模组根据 DEVOUR 游戏内语音的频谱估计五元音口型（`aa`、`ih`、`ou`、`ee`、`oh`），用音量控制张嘴幅度。本地角色使用游戏已有的采集缓冲区，远程角色各自使用对应玩家的播放音频。模组不会单独开启麦克风、保存音频或额外发送网络消息，也不读取 Discord 通话。

眨眼和每个元音分别优先使用标准 VRM 绑定，其次查找 VRChat、MMD 形态键。缺失的元音不驱动。静音或无法读取语音时嘴会自然闭合。频谱估计会受音色和播放质量影响，联机效果待实测。

## 怪物换装

在「外观 → VRM」点击「对象 · 玩家」循环切换到主怪、小怪。选模型后点「设置」，「恢复原版」只清空当前对象。预览使用玩家骨架。个人选择保存在本机，单人或当房主时直接生效。

客机默认跟随房主。按 F6 或点外观页的「跟随房主」，本局改用你自己的两项设置，包括你选择的原版。再按一次恢复跟随。回到大厅或断开后重置。F5 和玩家换装不受影响。

只有使用 Unity Humanoid 骨架的主怪和小怪会替换。缺少模型或无法匹配时保留原版。换装只改变本机显示。

开场、突脸和胜败过场会沿用本局的主怪、小怪设置。仅替换能识别的人形角色，蜘蛛形态等非人形怪物保留原版。

怪物死亡时，VRM 会跟随可见身体的骨架，并在能读取原版溶解进度时同步特效。布娃娃动作、透明部位和过场时机仍待实机验证。

## 联机同步

房主和想互相看到模型的玩家使用相同协议的构建，各自在本机准备模型。房主通过 Photon 玩家属性声明协议版本、通道编号、房间指纹和本次会话标记。模型 ID 只走独立的 Photon Bolt 通道，不传模型文件、路径、姓名或语音。自定义 ID 中请勿填写私人信息。

客机确认房主声明匹配后才发送自己的选择。房主按实际连接绑定角色，只向已声明参与的连接发送角色实体编号和模型 ID 列表。未装模组的玩家不需要操作。房主未安装或无法确认 Photon 房间信息时，仅本机换装生效。缺少对应文件时显示原版角色。混合房间及语音仍待实测。

## 使用

从 [GitHub Releases](https://github.com/CQMHV/DEVOUR-VRMAvatarMod/releases/latest) 或 [Nexus Mods](https://www.nexusmods.com/devour/mods/29) 下载 Windows x64 压缩包。两个平台提供相同的手动安装包。

在 Steam 库中右键 DEVOUR，选择「管理 → 浏览本地文件」。

1. 关闭游戏。将 [BepInEx Unity IL2CPP Windows x64](https://builds.bepinex.dev/projects/bepinex_be) 安装到包含 `DEVOUR.exe` 的目录，首次启动到主菜单后退出。已经装好的本机可跳过这一步。
2. 将安装包里的 `BepInEx` 和 `DEVOUR-VRMAvatarMod` 放到该目录，合并文件夹。不要覆盖自己的模型。
3. 在 `DEVOUR-VRMAvatarMod/Models/` 放置可信、自包含的 VRM 1.0 模型。目录为空是正常的，放入文件后点击「刷新」。
4. 启动游戏，选择「单人玩家 → 外观」，点击表情图标下方的 **VRM**。点击模型卡片可试穿，点击「穿戴」后才保存。用鼠标拖动预览角色可以转动查看。
5. 点击「后退」回到选角，进入地图后按 **F5** 切换第一、第三人称。原版动作期间会显示 VRM，由游戏控制镜头。动作结束后恢复当前 F5 设置。镜头空间不足时暂时恢复原视角。

### 外观页操作

「深度修复」默认开启，立即生效并保存。若透明发丝遮挡异常，可点击关闭，恢复原渲染队列。只影响本机显示。

- 「刷新」会重新扫描本地模型目录。新增模型后无需重启游戏。
- 「恢复原版」清除本地穿戴选择，保留模型文件。选中可用的原版衣服也会解除 VRM。原版的解锁、购买和账号物品不变。
- 切到其他分类或退出外观页会结束试穿。
- 开发版支持局内换装。按 **Esc**，在右侧 **VRM** 区域选择「玩家」「主怪」或「小怪」，用左右箭头选模型，点「应用」保存。第 0 项为原版。只浏览再关闭菜单不会换装。新增模型后可点「刷新」。客机跟随房主时，修改个人怪物设置后需点「跟随房主」或按 F6 才会在本局使用自己的设置。

## 模型与设置

- 支持子目录、嵌入式 PNG/JPEG、标准人形骨骼、每顶点最多四个骨骼权重、VRM 眨眼预设和 SpringBone。模型原点应位于脚下，网格须包含法线。请使用有权使用的模型。
- 直接放入的文件按内容识别，改名不影响选择。如果需要固定 ID，在独立模型子目录放一个 `avatar.json`，内容如 `{"id":"studio.avatar","model":"MyAvatar.vrm"}`。同一 ID 的多个文件会一起列入异常。模型缺失时恢复游戏显示，修复文件后点击「刷新」。
- 选择存储于 `BepInEx/config/devour.vrmavatarmod.cfg`。关闭游戏后可调整 `NightFill` 控制第三人称模型暗部亮度，默认 0.08，范围 0 至 0.4。开发版 F5 渲染角色时会借用原版表情灯，做动作时仍由游戏控制灯光和镜头。设为 0 后，F5 只使用场景照明。
- 运行日志见 `BepInEx/LogOutput.log`，查找 `DEVOUR-VRMAvatarMod`。卸载时先退出游戏，移除 `BepInEx/plugins/Devour.VRMAvatarMod/Devour.VRMAvatarMod.dll`。无需移除整个 BepInEx 文件夹。模型和配置可保留。

## 原生 Humanoid 动画

插件在模型载入时创建 Unity Humanoid Avatar，使用游戏角色的 HumanPoseHandler 读取身体姿态及 95 个肌肉通道，交给 VRM Avatar 求解。手脚按各自骨架比例运动。预览和角色使用相同的姿态路径。眨眼、弹簧骨骼和第三人称镜头独立运行。

本机 DEVOUR 的 IL2CPP 版本裁掉了 HumanPoseHandler 的托管类。插件通过 Il2CppInterop 调用 Unity 2022.3 的原生接口。使用的引擎版本为 2022.3.62f2，游戏更新后需重新验证。无法建立原生 Avatar 时保留原版角色显示，在 BepInEx 日志中报告错误。

## 范围

原版玩家混合房间尚待实测。不支持 VR 视角或宠物替换。使用 Unity Standard 材质，无法完整呈现 MToon 特效。不同体型可能出现手部与物品错位或衣物穿插。第三人称只调整渲染时的镜头位置，游戏交互仍以原始视角为准，近距离交互可按 F5 切回。

## 从源码构建

使用 PowerShell 7 和 .NET 9 SDK。插件针对 BepInEx 的 .NET 6 运行时，编译需要本机 DEVOUR 首次启动生成的程序集。测试无需游戏。

```powershell
./build.ps1 -TestsOnly
./build.ps1 -GameRoot 'C:\Program Files (x86)\Steam\steamapps\common\Devour' -Package
```

安装包和校验文件位于 `artifacts/packages/`，发行说明位于 `artifacts/release-notes.md`，可使用 `-Artifacts` 指定其他位置。脚本不会自动安装、发布或启动游戏。来源与许可见 [NOTICE.md](NOTICE.md)。
