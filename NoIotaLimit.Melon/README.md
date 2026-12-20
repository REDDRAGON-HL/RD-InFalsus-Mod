# InFalsusNoIotaLimit

取消 **粒子和残迹总数上限**。

1. 把 `IotaInventory.MaxTotalIotaCount` 改成 `UInt16` 最大值 **65535**
2. 把 UI 里硬编码的 9999 比较（1.5 的 `HubScene._bj` 里两处 `cmp r14d, 9999`）改成
   `cmp r14d, 65535`，让粒子数量显示和界面元素不再按 9999 截断
3. 把街机模式（DIVE RECORD）的 **残迹**上限 `ArcadeModeSaveStateV2.MaxNumArcadeCurrency` 也改成 **65535**

## 安装

MelonLoader：

```
Mods/InFalsusNoIotaLimit.dll
```

启动后日志里应能看到：

```
[InFalsusNoIotaLimit] loading: removing the 9999 particle cap
[InFalsusNoIotaLimit] MaxTotalIotaCount 9999 -> 65535
[InFalsusNoIotaLimit] UI cap patch: 2 site(s)
```
