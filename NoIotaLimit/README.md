# InFalsusNoIotaLimit

取消 **粒子和残迹总数上限**。

**English:** Removes the particle and Remnants total caps.

1. 把 `IotaInventory.MaxTotalIotaCount` 改成 `UInt16` 最大值 **65535**
2. 把 UI 里硬编码的 9999 比较（1.5 的 `HubScene._bj` 里两处 `cmp r14d, 9999`）改成
   `cmp r14d, 65535`，让粒子数量显示和界面元素不再按 9999 截断
3. 把街机模式（DIVE RECORD）的 **残迹**上限 `ArcadeModeSaveStateV2.MaxNumArcadeCurrency` 也改成 **65535**

## 安装

BepInEx 6 IL2CPP：

```
BepInEx/plugins/InFalsusNoIotaLimit.dll
```

启动后日志里应能看到：

```
[InFalsusNoIotaLimit] loading: removing the 9999 particle cap
[InFalsusNoIotaLimit] UI cap patch: 2 site(s)
[InFalsusNoIotaLimit] inventory guard installed
[InFalsusNoIotaLimit] MaxTotalIotaCount 9999 -> 65535
```

## 配置

`BepInEx/config/RedDragon.InFalsusNoIotaLimit.cfg`

```ini
[General]
PatchUiCap = true
```

- `PatchUiCap = true`：同时改 UI 的 9999 比较（默认）
- `PatchUiCap = false`：只改功能上限，UI 仍按 9999 显示/隐藏元素