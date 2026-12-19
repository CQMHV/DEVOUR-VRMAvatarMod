# DEVOUR-VRMAvatarMod

[English](README.md) · [联机验收](TESTING.md) · [更新日志](CHANGELOG.md) · [许可与来源](NOTICE.md)

**联机测试中。** 原 1.0.0 已撤下。旧包仅支持本地外观，请勿用于联机验证。正式版需先通过双端实测。

在 Windows x64 桌面版 DEVOUR 中，用本地 VRM 1.0 模型替换角色。打开 **外观 → VRM** 试穿，进入地图后按 **F5** 切换视角。

## 联机同步（待双端验证）

两人使用同一测试包，并各自准备要显示的模型。模型文件不会传给队友。测试版在共同的 Steam 大厅中将当前穿戴的模型 ID 写入自己的成员数据，大厅成员可读取该 ID。接收端用游戏提供的 Steam 身份和连接编号核对角色，再查找本地模型。没有共同 Steam 大厅时不进行同步。选择原版时清除标识。文件缺失、ID 冲突或无法确认归属时，该玩家保持原版外观。使用自定义 ID 时，请勿写入私人信息。

## 使用

1. 关闭游戏。将 [BepInEx Unity IL2CPP Windows x64](https://builds.bepinex.dev/projects/bepinex_be) 安装到包含 `DEVOUR.exe` 的目录，首次启动到主菜单后退出。已经装好的本机可跳过这一步。
2. 将安装包里的 `BepInEx` 和 `DEVOUR-VRMAvatarMod` 放到该目录，合并文件夹。不要覆盖自己的模型。
3. 在 `DEVOUR-VRMAvatarMod/Models/` 放置可信、自包含的 VRM 1.0 模型。安装包已附带可直接试用的 Lumen。
4. 启动游戏，选择「单人玩家 → 外观」，点击表情图标下方的 **VRM**。点击模型卡片可试穿，点击「穿戴」后才保存。用鼠标拖动预览角色可以转动查看。
5. 点击「后退」回到选角，进入地图后按 **F5** 切换第一、第三人称。镜头空间不足时暂时恢复原视角。

### 外观页操作

- 「刷新」会重新扫描本地模型目录。新增模型后无需重启游戏。
- 「恢复原版」清除本地穿戴选择，保留模型文件。选中可用的原版衣服也会解除 VRM。原版的解锁、购买和账号物品不变。
- 切到其他分类或退出外观页会结束试穿。此版本的选模入口位于外观页，对局内只提供视角切换。

## 模型与设置

- 支持子目录、嵌入式 PNG/JPEG、标准人形骨骼、每顶点最多四个骨骼权重、VRM 眨眼预设和 SpringBone。模型原点应位于脚下，网格须包含法线。请使用有权使用的模型。
- 直接放入的文件按内容识别，改名不影响选择。如果需要固定 ID，在独立模型子目录放一个 `avatar.json`，内容如 `{"id":"studio.lumen","model":"Lumen.vrm"}`。同一 ID 的多个文件会一起列入异常。模型缺失时恢复游戏显示，修复文件后点击「刷新」。
- 选择存储于 `BepInEx/config/devour.vrmavatarmod.cfg`。关闭游戏后可调整 `NightFill` 控制第三人称模型暗部亮度，默认 0.08，范围 0 至 0.4，0 表示只使用场景照明。模组不修改地图光源。
- 运行日志见 `BepInEx/LogOutput.log`，查找 `DEVOUR-VRMAvatarMod`。卸载时先退出游戏，移除 `BepInEx/plugins/Devour.VRMAvatarMod/Devour.VRMAvatarMod.dll`。无需移除整个 BepInEx 文件夹。模型和配置可保留。

## 原生 Humanoid 动画

插件在模型载入时创建 Unity Humanoid Avatar，使用游戏角色的 HumanPoseHandler 读取身体姿态及 95 个肌肉通道，交给 VRM Avatar 求解。手脚按各自骨架比例运动。预览和角色使用相同的姿态路径。眨眼、弹簧骨骼和第三人称镜头独立运行。

本机 DEVOUR 的 IL2CPP 版本裁掉了 HumanPoseHandler 的托管类。插件通过 Il2CppInterop 调用 Unity 2022.3 的原生接口。使用的引擎版本为 2022.3.62f2，游戏更新后需重新验证。无法建立原生 Avatar 时保留原版角色显示，在 BepInEx 日志中报告错误。

## 范围

联机显示尚待实测。不支持 VR 视角、宠物替换或语音口型。使用 Unity Standard 材质，无法完整呈现 MToon 特效。不同体型可能出现手部与物品错位或衣物穿插。第三人称只调整渲染时的镜头位置，游戏交互仍以原始视角为准，近距离交互可按 F5 切回。

## 从源码构建

使用 PowerShell 7 和 .NET 9 SDK。插件针对 BepInEx 的 .NET 6 运行时，编译需要本机 DEVOUR 首次启动生成的程序集。测试无需游戏。示例模型可用 Python 3 标准库运行 `sample/make_lumen.py` 重新生成。

```powershell
./build.ps1 -TestsOnly
./build.ps1 -GameRoot 'C:\Program Files (x86)\Steam\steamapps\common\Devour' -Package
```

构建输出位于 `artifacts/`，可使用 `-Artifacts` 指定其他位置。脚本不会自动安装、发布或启动游戏。来源与许可见 [NOTICE.md](NOTICE.md)。
