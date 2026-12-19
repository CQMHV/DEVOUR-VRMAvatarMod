# Model files / 模型文件

Place a trusted, self-contained VRM 1.0 file under `DEVOUR-VRMAvatarMod/Models/` beside the game executable. Open **Appearance → VRM → 刷新**. Select a card to preview it, then choose **穿戴** to save.

The automatic ID comes from file contents. Renaming the file is fine. Exporting it again can change its ID. For co-op, start with identical files on each PC.

## Optional fixed ID / 可选的固定 ID

Put `Robot.vrm` and `avatar.json` together in `Models/Robot/`. Use the same unique ID on every participating PC. Avoid personal information in IDs.

```json
{"id":"studio.robot","model":"Robot.vrm"}
```

将自包含的 VRM 1.0 文件放入游戏目录的 `DEVOUR-VRMAvatarMod/Models/`。进入「外观 → VRM」，点「刷新」，选中卡片后点「穿戴」。

默认 ID 由文件内容生成。改文件名不影响匹配，重新导出可能改变 ID。联机时建议每台电脑都使用同一份文件。需要固定 ID 时，按上例将模型和 `avatar.json` 放进独立子目录。各端使用同一个唯一 ID，请勿写入个人信息。
