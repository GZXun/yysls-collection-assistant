# yysls-collection · 燕云十六声采集助手

**原项目作者：mxyooR。** 本仓库由 GZXun 发布，由于原作者退游停止更新并且原项目已失效所以该版本助手是在原版定点采集助手基础上开发的 Windows C# 版本。[原作者主页](https://github.com/mxyooR) · [原项目 yysls_collection_helper](https://github.com/mxyooR/yysls_collection_helper)

用于 Windows 的《燕云十六声》定点采集助手。到达采集位置后，助手按设定的按键采集，并从左侧获取播报确认结果。

## 下载与运行

1. [下载最新版 Windows x64 单文件 EXE](https://github.com/GZXun/yysls-collection/releases/latest/download/yysls-collection.exe)。也可以到 [Releases](https://github.com/GZXun/yysls-collection/releases) 查看更新说明和历史版本。
2. **需要管理员身份运行。** 右键下载的 EXE，选择 **以管理员身份运行**，在 Windows 提示中确认。
3. 在游戏中绑定采集键。打开助手，在「采集物名称」填入游戏播报里的完整名称，点击「采集按键」框，再按一下对应的键。例如，主键盘数字 1 或鼠标侧键。
4. 在「统计物品 1」和「统计物品 2」填写要累计的名称，空栏可以留着。设置采集间隔后点击「开始采集」，切回游戏窗口。点击「停止」可结束任务。

成功后按设定的间隔进行下一轮。若在识别等待时间内未确认目标物品，助手会在 10 秒后重试。文字识别依赖 Windows 的简体中文 OCR 组件。使用前请查阅游戏运营方有关自动采集的现行规则。

## 版本与源码

每个版本的 Release 页面均提供对应的 EXE 和源码，可在该版本的发布说明中核对 EXE 的 SHA-256。

对应 C# 源码在 `src`，图像模板在 `image`。开发者在 Windows 上安装 .NET Framework 4.x 和 Windows SDK 10.0.26100.0 后，可在 PowerShell 中运行 `.\build.ps1`，编译结果在 `bin` 目录。

## 来源与许可

| 部分 | 与原项目的关系 |
| --- | --- |
| 工作流程 | 沿用定点采集、前台窗口检查、采集间隔、两项物品统计和可选自动服药等设计。 |
| 程序代码 | 原版由 7 个 Python 文件实现，使用 Flet 和 EasyOCR。本发布版由 7 个 C# 源文件实现，使用 Windows Forms 和 Windows OCR。采集时发送用户绑定的按键，再跟踪左侧滚动播报的物品和数量；识别超时后 10 秒重试。 |
| 图像模板 | `image/` 中的 5 张 PNG 全部来自原项目，包括 2 张药品模板和 3 张背包工具模板。逐文件核对后，5 张的 SHA-256 均与原版一致。 |

本仓库保留原项目的 [GPLv3 许可证全文](./LICENSE)。
