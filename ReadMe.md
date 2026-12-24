# Minecraft 中国版基岩存档转换器

在网易《我的世界》中国版（基岩版）存档与国际版（Bedrock Edition）存档之间互相转换。

- **解密**：中国版存档 → 国际版存档
- **加密**：国际版存档 → 中国版存档，并补写中国版需要的标记文件

> **只想解密？** 可以直接使用 [ihaiming](https://github.com/ihaiming) 开发的纯浏览器在线工具 [NetEaseMC-Decryptor](https://mc.hm0.top/)：零安装、文件只在本地处理、不上传服务器，支持 ZIP 和文件夹，手机也能用，完全开源（GPL-3.0）。本项目额外支持“国际版 → 中国版”加密和命令行批处理。

> 转换会直接修改你选择的存档文件夹，请先复制一份存档再操作。默认会保留备份。
> 本工具通过随附的 `XOREncryptDLL.dll` 在本地完成转换，不上传存档。

## 功能

- 图形界面和命令行两种用法
- 自动备份；先完整生成结果，再替换原文件
- 支持多层子目录，以及中文或带空格的路径
- 解密时自动识别已加密文件
- 加密时只处理 `db/` 下的 LevelDB 文件，已加密文件自动跳过
- 加密后补写 `netease_world_behavior_packs.json` 和 `netease_world_resource_packs.json`（已存在则保留）

## 下载与使用

1. 从 [Releases](https://github.com/Carbonateds/MCWorld-Converter/releases/latest) 下载并解压。
2. 关闭游戏，复制一份需要转换的存档。
3. 运行 `Minecraft World Converter.exe`。
4. 选择存档文件夹（通常包含 `level.dat` 和 `db`）。
5. 按提示输入 `0` 解密或 `1` 加密。
6. 转换成功后，把存档放到对应版本的存档目录：解密后的放国际版，加密后的放中国版。

详细教程：[Bilibili 图文教程](https://b23.tv/7o1DQRC)

运行环境：Windows + .NET Framework 4.7.2 或更高版本。请保持解压后的目录结构，不要把 exe 单独移走。

## 命令行

```bat
"Minecraft World Converter.exe" "D:\saves\MyWorld" 0
"Minecraft World Converter.exe" "D:\saves\MyWorld" 1
"Minecraft World Converter.exe" "D:\saves\MyWorld" 1 --no-backup
```

| 参数 | 说明 |
| --- | --- |
| 第一个参数 | 存档文件夹，包含 `level.dat` 和 `db` |
| `0` / `1` | `0` 解密（中国版 → 国际版），`1` 加密（国际版 → 中国版） |
| `--no-backup` | 不创建备份；不建议在唯一的存档上使用 |

不带参数运行会弹出文件夹选择窗口并询问模式；`-h` 或 `--help` 显示帮助。命令行模式不会弹出成功/失败对话框，适合批量处理。

## 备份与安全

- 默认把将被修改的文件复制到存档同级的 `<存档名>_mcworld_backup_<时间>/`。
- 扫描时跳过符号链接、目录联接、备份目录和残留的 `.mcwctmp` 临时文件。
- 转换结果先生成到临时文件，再替换原文件；单个文件失败不会中断其他文件。
- 需要恢复时，从备份目录复制对应文件覆盖回去即可。
- 日志默认写入当前目录的 `ConvertLog.txt`；当前目录不可写时使用系统临时目录的 `MCWorld-Converter.log`。
- 建议在关闭游戏后转换，避免文件被占用。转换失败时，先检查游戏是否已退出、目录是否可写，并查看日志。

## 已知限制

- 中国版中“资源工坊”存档据传有特殊二次加密，目前无法解密。
- 不同游戏版本的存档格式可能不同，建议先在存档副本上验证。

## 从源码构建

用 Visual Studio 2022 打开 `MCWorld-Converter.sln` 构建即可；项目已移除 WindowsAPICodePack 和 NuGet 依赖，不需要还原包。

## 反馈与贡献

使用中遇到问题或者有改进建议，欢迎到 [Issues](https://github.com/Carbonateds/MCWorld-Converter/issues) 反馈，也欢迎提交 PR。本项目已经有一段时间了，欢迎一起继续维护。

## 相关项目

### [NetEaseMC-Decryptor](https://github.com/ihaiming/NetEaseMC-Decryptor) — 浏览器在线工具

由 [ihaiming](https://github.com/ihaiming) 维护的纯前端网易版存档解密工具，特点是零安装、零上传、完全开源（GPL-3.0）。

- 在线使用：[mc.hm0.top](https://mc.hm0.top/)（提供中文和英文界面）
- 支持直接上传 ZIP，或选择存档文件夹；自动识别存档结构
- 所有解密都在浏览器本地完成，文件不会上传到服务器
- 提供响应式界面，适配桌面和移动设备
- 据其 README 说明，已实测支持网易版 `3.3.35.270123` 及以下版本

如果需求只是“中国版 → 国际版”解密，这个在线工具会更方便；本项目额外支持“国际版 → 中国版”加密、命令行批处理和 Windows 桌面使用。两个项目各有侧重，也会互相推荐；NetEaseMC-Decryptor 的 README 里同样列出了本项目。

### [MinecraftWorld-Decryption-Tools](https://github.com/Redamancy520/MinecraftWorld-Decryption-Tools)

由 [Redamancy520](https://github.com/Redamancy520) 维护的 C# 网易版地图解密工具，为本项目提供了灵感和参考。

感谢 [ihaiming](https://github.com/ihaiming) 和 [Redamancy520](https://github.com/Redamancy520) 的贡献。更多社区实现（例如 Java、Node.js 版本）可以在 [NetEaseMC-Decryptor 的 README](https://github.com/ihaiming/NetEaseMC-Decryptor) 里看到，也欢迎其他实现来交流。

---

本项目为非官方工具，与网易或 Mojang 无关。
