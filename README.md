# Magpie Profile Tool V6

**[中文](README.md) | [English](README_EN.md)**

Windows 上的 Magpie 应用配置管理工具：拖动排序、固定置顶、批量删除、搜索分页，并提供主题和全窗口背景。

**母项目 / Upstream：[Blinue/Magpie](https://github.com/Blinue/Magpie)**。本项目是独立的第三方配套工具，读写 Magpie 的 `config.json`，不包含 Magpie 缩放引擎，不是官方版本，也不代表上游维护者。无需修改或重新编译官方 Magpie。请从[母项目 Releases](https://github.com/Blinue/Magpie/releases)获取 Magpie。

## 下载与开始使用

从本仓库 **[Releases](https://github.com/cyd12324/MagpieProfileTool/releases)** 下载 `MagpieProfileTool-V6.0-Portable.zip`，完整解压到可写目录，运行 `MagpieProfileTool.exe`，保留旁边的 `MagpieProfileTool.exe.config`。

1. 先安装并运行一次 Magpie，添加需要管理的应用配置。
2. 打开本工具，检查顶部显示的配置路径；未识别时点 **「切换配置…」**，选择 `Magpie.exe` 和它实际使用的 `config.json`。
3. 拖动、固定或排序应用。调整先留在预览中，可撤销、重做。
4. 点击 **「保存并启动 / 重启 Magpie」** 使配置生效。重启会结束当前缩放会话。

系统要求：Windows 10/11 标准桌面环境、.NET Framework 4.6 或更高版本及 WPF。便携版无需 Python、SDK 或额外包；通常无需管理员权限。程序为 AnyCPU。当前环境已验证，未在独立的 Win10 x86、ARM64 和管理员 UAC 环境逐一实测。

## 产品截图

以下是 V6 实际 WPF 界面的离屏渲染截图，使用虚构应用数据和程序生成的渐变背景；配置/图片的本机路径已遮蔽。当前程序界面为中文，英文说明可对照按钮名称操作。

### 浅色主题：以应用列表为中心

![V6 浅色主题及全窗口背景](docs/images/light.png)

顶部集中搜索、排序、固定、移动、删除、切换配置和设置；底部提供分页、保存及 Magpie 启动/重启。默认附近尺寸列表占内容区约 85%～86%，大窗口接近 90%，窄窗口优先保留操作按钮。

### 黑色主题：背景贯穿列表与工具栏

![V6 黑色主题及全窗口背景](docs/images/dark.png)

V6 修复了遮罩叠加导致背景几乎不可见的问题。图片覆盖整个窗口内容区，随窗口缩放；滚动和翻页不移动背景。系统标题栏由 Windows 绘制。

### 外观设置：一键铺满背景

![V6 外观设置](docs/images/settings.png)

支持浅色、黑色、跟随系统；标准/紧凑密度；PNG/JPG/JPEG/BMP 背景。点击 **「一键铺满背景」** 可设置等比裁切铺满、背景强度 100%、主题遮罩 20%、列表底色不透明度 30%。先实时预览，点击 **「应用」** 才保存，取消或 Esc 恢复原状。

## 主要功能

| 功能 | 行为 |
| --- | --- |
| 排序与固定 | 自然升序/降序、拖动、多选移动、置顶固定；固定区顺序不受普通排序影响 |
| 搜索与分页 | 搜索名称或路径；10/20/50/100 条每页；先搜索全部数据再分页 |
| 删除 | 单条或批量删除前展示确认；仅移除应用配置，不卸载应用或删除 EXE |
| 撤销与重做 | 未保存调整可撤销/重做；保存成功清空撤销历史 |
| 自动同步 | 合并 Magpie 外部新增、删除和参数修改；不完整 JSON 暂缓读取 |
| 保存保护 | 保存前备份、冲突检查、同目录临时文件原子替换 |
| 程序启动 | 顶部「启动」运行单个有效 EXE；底部按钮保存并启动/重启 Magpie |
| 图标与定位 | 加载应用图标；双击路径在资源管理器中定位；长名称/路径换行 |

搜索期间不能拖动；可使用固定或「移动到…」。Ctrl+A 只选择当前页可见项，批量删除仅作用于选中项，默认配置始终保留。翻页不改变保存范围，保存处理完整配置。

## 重点：Magpie 的 config.json

**`config.json` 是 Magpie 的主配置，`settings.json` 是本工具自己的偏好文件，两者不同。发行包不附带你的真实配置，请选择 Magpie 已生成的文件。**

### 如何找到正确文件

| 模式 | 常见位置 |
| --- | --- |
| Magpie 便携模式 | `Magpie.exe` 所在目录下的 `config\config.json` |
| 用户配置模式 | `%LOCALAPPDATA%\Magpie\config\config.json`，或其版本子目录（如 `vN\config.json`）；实际位置以当前 Magpie 使用的文件为准 |

工具优先识别所选程序旁的便携配置，否则尝试从其 `logs\magpie.log` 中识别最近的配置路径。日志缺失或格式不匹配时需手动选择；不会仅凭版本号最大就认定配置。保存并重启前还会校验该文件与所选 Magpie 的绑定，无法确认时应退出 Magpie 后「仅保存」并手动启动。

### 与本工具有关的字段

| 字段 | 用途与处理方式 |
| --- | --- |
| `profiles` | 应用配置数组，决定列表顺序；工具移动完整对象或移除明确选中的对象 |
| `profiles[0]` | 默认配置；保持在首位，不参与应用排序或删除 |
| `name` | 应用显示名称，用于展示与搜索；名称不是唯一标识 |
| `packaged` | 布尔值，表示是否为打包/商店应用 |
| `pathRule` | 程序路径匹配规则；打包应用中可能是 AUMID，不能当 EXE 路径启动 |
| `classNameRule` | 窗口类匹配规则；与 `packaged`、`pathRule` 共同用于识别应用 |
| `scalingMode` 等参数 | 由 Magpie 定义与管理；本工具保留原值，不负责编辑缩放算法参数 |
| 未知字段及其他顶层内容 | 保留原始文本，避免丢失新版本字段或数字精度 |

结构示意（**不是可替换真实配置的完整模板**）：

```json
{
  "profiles": [
    { "scalingMode": 0 },
    {
      "name": "Example Game",
      "packaged": false,
      "pathRule": "C:\\Games\\Example\\Game.exe",
      "classNameRule": "ExampleWindowClass",
      "scalingMode": 0
    }
  ]
}
```

可查看 [examples/config.example.json](examples/config.example.json)。它仅展示本工具读取的结构，省略 Magpie 的其他全局设置；不要覆盖真实 `config.json`。新增应用及修改缩放参数请在 Magpie 中完成。

### 保存、备份与恢复

- 调整顺序或确认删除后仅改变预览；点击保存才写入选中的 `config.json`。
- 「保存并重启」流程：请求正常退出 → 等待退出 → 重新读取最后配置 → 合并调整 → 备份与保存 → 启动原程序。15 秒未退出会停止操作，不强杀、不写入。
- 「仅保存」适合 Magpie 已退出时；运行中的 Magpie 可能退出时写回旧状态，且不会自动热加载新顺序。
- 保存保留未删除配置对象的原始文本、数字精度、未知字段、UTF-8 BOM 及 `profiles` 数组之外的内容；对象间空白可能规范化。
- 自动备份位于工具目录 `data/<配置路径标识>/backups/`；固定信息位于同级 `pins.json`，不向 Magpie 配置添加自定义固定字段。
- 「恢复备份中的顺序」只恢复顺序和固定状态到预览，不恢复已保存删除的应用。恢复完整配置需先退出 Magpie，再用完整备份替换 `config.json`；这也会回退该备份中的其他设置。
- 路径/窗口匹配规则变化视为新应用；冲突或非法 JSON 会阻止覆盖。未来 Magpie 配置或退出消息变化可能需要更新本工具。

## 工具自己的文件与升级

| 文件 | 内容 |
| --- | --- |
| `settings.json` | `Exe`、`Config` 路径、窗口宽高、`PageSize`、`Appearance`、`AppearanceVersion` |
| `assets/backgrounds/` | 已应用背景的副本；移动工具时一起携带，清除背景仅取消引用 |
| `data/<配置路径标识>/pins.json` | 按配置路径隔离的固定记录 |
| `data/<配置路径标识>/backups/` | 保存前的完整配置与固定记录备份 |
| `error.log` | 本地异常日志，不自动上传 |

`Appearance` 包含 `Theme`（Light/Dark/System）、`Background`、`Fit`（Fill/Fit/Center）、`Density`（Standard/Compact），以及 0～1 的 `ImageOpacity`、`ShadeOpacity`、`ListOpacity`。推荐通过设置界面调整。背景上限 40 MB / 8000 万像素，显示解码最长边限制为 2560 像素。

升级时把 `MagpieProfileToolV6` 与旧版目录并排放置，首次运行按 V5→V4→V3→V2→V1 的顺序继承设置和固定记录，不修改旧目录。V5 背景首次迁移会调整为 V6 推荐透明度；已保存的 V6 自定义设置不会反复重置。

快捷键：Ctrl+F 搜索；Ctrl+A 选择当前页；Ctrl+Z/Y 撤销/重做；Alt+↑/↓ 移动；Esc 清空搜索或取消拖动。搜索框内仍使用正常文本编辑快捷键。

## 从源码构建

在 Windows PowerShell 中进入仓库根目录：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Tests
.\tests\TestRunner.exe
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\BuildIntegration.ps1
.\tests\Integration.exe .\tests\isolated-runtime
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\package.ps1
```

使用系统 .NET Framework `csc.exe` 和 WPF 引用，无需 NuGet 或 Visual Studio。`src/` 为完整 C#/XAML 源码；`tests/` 含配置保存、删除、同步、分页、主题及 V6 背景测试。测试使用合成数据与隔离的模拟 Magpie；不会代表全部真实平台已验证。`src/make_icon.py` 仅用于重新生成图标，需要 Python/Pillow，常规构建不需要。

## 开源、致谢与反馈

本项目以 **GNU GPL v3.0** 开源，见 [LICENSE](LICENSE)。感谢 [Blinue/Magpie](https://github.com/Blinue/Magpie) 及其贡献者提供母项目；Magpie 自身的版权和许可证归其权利人所有。本仓库与上游之间是配套工具关系，不是 GitHub fork，也不暗示官方背书。

问题请提交到[本仓库 Issues](https://github.com/cyd12324/MagpieProfileTool/issues)，附工具版本、Magpie 版本和复现步骤。配置文件可能包含本机路径及应用列表，反馈时使用脱敏片段或示例数据。
