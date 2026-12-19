# DEVOUR-VRMAvatarMod 1.0.0 本机验收

2026-12-20，Windows x64，DEVOUR v6.0.37，Steam Build 26959840，Unity 2022.3.62f2，BepInEx 6.0.0-be.794。仅使用单人模式。

## 构建与模型

- PowerShell 7 运行 `./build.ps1 -TestsOnly`。58 项模型解析、异常隔离、ID、文件变更、网格、眨眼、弹簧骨骼和示例模型检查通过。完整构建零警告、零错误。界面另行手动验证。
- 本机扫描到 4 个有效模型，0 个异常。Chiffon、Chocolat、Plum 为用户本机自备的 VRM 1.0 文件，不随插件分发。Lumen 随包提供。

## Unity 原生读写验证

在替换姿态传递代码前，用单独的本机测试插件创建四个 Avatar。四个模型均通过 Unity 的 isValid 和 isHuman 校验。Unity 报告 55 个骨骼槽和 95 个肌肉通道。实际映射的骨骼数随模型而异。

对每个离屏模型读取 Left Forearm Stretch（索引 42），从约 0.999916 改为 -0.4，调用 SetHumanPose，再调用 GetHumanPose。四次回读均与设定值相差不到 0.000001，左肘局部旋转变化约 111.99°。这项检查验证了原生写入会改变骨骼。测试插件已移除，正式版不会写入测试姿态。

## 游戏内复核方法

1. 从单人玩家进入外观，在第五个 VRM 标签中切换模型。检查完整身体、待机时双臂和抬手时的肘部。点击穿戴，后退到选角。
2. 在选角确认朝向、站位和手电筒。以 Nathan 进入普通难度农舍，获得控制后按 F5，短按 W 并观察动作，再按 F5 切回。
3. 在 BepInEx 日志核对 Humanoid transfer。hip distance 为首帧两副骨架髋部的世界距离，受身材和姿势影响，不能据此判断指尖或鞋底是否精确接触。返回主菜单后再次进入单人外观，检查恢复原版。

引擎接口参考 [GetHumanPose](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/HumanPoseHandler.GetHumanPose.html) 和 [SetHumanPose](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/HumanPoseHandler.SetHumanPose.html)。执行时需分别检查具有父节点的预览角色与实际地图角色。

## 发布前游戏内复测

- 1920 × 1080 下从 Nathan 的单人选角进入外观，依次预览 Lumen、Chocolat、Chiffon、Plum。四者均完整入镜，Chocolat 侧身抬臂、Plum 抬臂后回到待机均可见。仅试穿，后退时仍显示原先穿戴的 Lumen。
- 在此游戏中，读取的姿态已包含 Animator 根节点的局部变换。写入时移除这一次变换，保留父节点对整套模型的影响。修正后 Chocolat 预览首帧的髋部距离为 0.006，Lumen 为 0.218。
- Lumen 在选角时手电筒靠近腕部，手柄与手掌有偏差。道具沿用原角色的挂点，模组没有强制移动手腕。
- 候选构建使用 Lumen 进入单人普通农舍，F5 切换到第三人称后模型可见，首帧髋部距离为 0.157，开灯后可见手臂弯曲。短按 W 后切回第一人称，经主菜单正常退出。BepInEx 本次日志未检出 Error、Exception 或 Fatal。
- 农舍夜景较暗，未确认每一步的脚底接触、手指贴合、长时间跑动及复杂互动。未进入联机房。保留用户选择的 Lumen。
- 1.0.0 沿用上述实测的插件逻辑，仅调整版本号和文档。游戏内复测使用候选构建。

