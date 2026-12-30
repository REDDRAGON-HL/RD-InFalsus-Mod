# In Falsus Mods

In Falsus 的 mod，都提供 **MelonLoader** 和 **BepInEx 6 IL2CPP** 构建

| Mod                        | 作用                               | 版本  | README                                                                                |
| -------------------------- | ---------------------------------- | ----- | ------------------------------------------------------------------------------------- |
| **InFalsusTextureSwap**    | 运行时替换立绘 | 1.3.0 | [使用与配置](TextureSwap/README.md)        |
| **InFalsusNoIotaLimit**    | 取消粒子和残迹总数上限    | 1.1.0 | [BepInEx](NoIotaLimit/README.md) · [MelonLoader](NoIotaLimit.Melon/README.md)         |
| **CustomSong**             | 从 `Charts/` 加载自制曲包，包含诸多功能          | 1.2.4 | [README](CustomSong/README.md) · [if 文件示例](CustomSong/IF.md)                      |

## 目录

```
mod/
├─ TextureSwap/                替换立绘
├─ NoIotaLimit/                NoIotaLimit 源码 + BepInEx 工程
├─ NoIotaLimit.Melon/          NoIotaLimit 的 MelonLoader 工程
├─ CustomSong/                 自制谱加载器
└─ LoaderCompat.BepInEx/       MelonLoader → BepInEx 兼容层
```

## 安装

### MelonLoader

把 DLL 放进游戏目录的 `Mods/`：

- `InFalsusTextureSwap.dll`（另需同目录的 `InFalsusTextureSwap.txt` 和压好的数据文件，见 `TextureSwap/README.md`）
- `InFalsusNoIotaLimit.dll`
- `CustomSong.dll`（曲包放在 `Charts/`，格式见 `CustomSong/README.md`）

### BepInEx

安装支持 Unity 6000.6 / IL2CPP v108 的 BepInEx 6 x64 加载器，可从 [BepInEx v108 非官方构建](https://github.com/REDDRAGON-HL/InFalsus-BepInEx/releases/tag/v6.0.0-be.999-v108) 下载

- `InFalsusTextureSwap.dll`、`InFalsusNoIotaLimit.dll`、`CustomSong.dll` → `BepInEx/plugins/`

### Thunderstore / r2modman / Gale

| 包               | 内容                                      | 依赖                             |
| ---------------- | ----------------------------------------- | -------------------------------- |
| `TextureSwap`    | `BepInEx/plugins/InFalsusTextureSwap/`    | BepInExPack_IL2CPP               |
| `NoIotaLimit`    | `BepInEx/plugins/InFalsusNoIotaLimit/`    | BepInExPack_IL2CPP               |
| `CustomSong`     | `BepInEx/plugins/CustomSong/`             | BepInExPack_IL2CPP               |

在 r2modman/Gale 里选 In Falsus → 建 profile → 安装包，或把 zip 拖进管理器导入。

