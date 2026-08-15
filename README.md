# NewDesk

<p align="center">
  <img src="Resources/app_icon.png" alt="NewDesk 图标" width="112" height="112">
</p>

<p align="center">
  面向 Windows 的桌面效率助手：把密码管理、提醒事项、桌面壁纸设计与动态信息展示集中在一个本地应用中。
</p>

<p align="center">
  <img alt="Version" src="https://img.shields.io/badge/version-2.5.0-2563EB">
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows-0078D4">
  <img alt=".NET" src="https://img.shields.io/badge/.NET-9.0-512BD4">
  <img alt="UI" src="https://img.shields.io/badge/UI-WPF-5C2D91">
</p>

NewDesk 以本地优先为设计原则。密码库、提醒、壁纸配置和动态数据源保存在当前 Windows 用户的数据目录中；应用同时提供自动锁定、剪贴板自动清理、备份校验、多语言、亮暗主题、托盘操作、全局快捷键和交互式教程。

> 当前版本：**2.5.0**<br>
> 目标平台：**Windows 10 / Windows 11，x64**<br>
> 技术栈：**C#、.NET 9、WPF、WebView2**

## 功能概览

### 密码管理

- 使用主密码解锁本地密码库，支持添加、编辑、搜索和快速复制账号或密码。
- 密码数据采用 AES-256 加密；密钥由 PBKDF2-SHA256、随机盐值和主密码派生。
- 支持弱密码与重复密码健康检查。
- 支持 TOTP 六位动态验证码。
- 可在闲置超时或 Windows 锁屏时自动锁定密码库。
- 可在复制敏感内容后按设置自动清空剪贴板。

### 提醒事项

- 支持一次性、公历每年和农历每年提醒。
- 支持到期时间、提前提醒、分类、备注、完成状态和稍后提醒。
- 提供自然语言时间解析和桌面通知。
- 日期选择器、弹窗与主界面会跟随亮色或暗色主题。

### 桌面壁纸与编辑器

- 管理本地壁纸库，支持顺序或随机轮换以及自定义轮换间隔。
- 提供向导模式和高级图层编辑模式。
- 可添加公历日期、农历日期、星期、动态数据和自定义文字。
- 支持画布内双击直接编辑文字、拖动定位、图层管理、对齐辅助线、撤销/重做和最终预览。
- 支持字体、字号、颜色、阴影、描边、背景、对齐方式和定位偏移。
- 一键排版会分析背景亮度和安全区域，自动调整字体颜色、字号、位置及元素间距。
- 内置 8 种排版风格：简约、仪表盘、电影感、杂志、均衡、紧凑、霓虹和玻璃。
- 多显示器分别渲染；横图用于竖屏时采用覆盖裁切，避免压缩变形。
- 实际桌面输出与编辑器使用统一渲染数据，尽量保持预览和最终壁纸一致。
- 内置 8 张 4K 壁纸，包含风景、城市、太空、人物、动漫灵感和抽象风格。

### 动态信息

- 支持 HTTP API、静态 HTML 和 WebView2 浏览器 DOM 三种取值方式。
- 输入 API 地址后可预览响应；JSON 响应支持树形浏览并直接点选字段。
- 浏览器模式可在网页中直接选择要显示的元素，并保存可重复执行的提取规则。
- 支持原始值、JSONPath、正则表达式及字段匹配等提取方式。
- 支持前缀、后缀、小数位、字节大小换算和安全转换脚本。
- 转换脚本支持 `replace`、正则替换、加减乘除、四舍五入、数字格式化、前后缀和大小写转换。
- 每个数据源可设置刷新周期和缓存周期；壁纸也可单独控制动态内容更新频率。
- 刷新策略会限制高成本请求：普通数据默认最低 5 分钟，高级模式最低 1 分钟，浏览器 DOM 最低 15 分钟，天气数据最低 30 分钟。
- 获取失败时保留缓存和错误状态，避免短暂网络故障导致壁纸内容消失。

### 桌面体验

- 支持跟随系统、亮色和暗色三种主题模式。
- 支持简体中文、繁体中文、英语、日语、韩语、法语、德语和西班牙语。
- 支持开机启动、关闭到托盘和托盘快捷菜单。
- 默认全局快捷键：`Ctrl+Alt+D` 显示主窗口，`Ctrl+K` 打开命令面板；均可在设置中修改。
- 内置分步骤交互式教程，可从帮助页面重新开始学习。
- 提供设置诊断、日志轮转、数据迁移和带完整性校验的备份恢复。

## 运行环境

使用已编译版本需要：

- Windows 10 或 Windows 11；
- [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0)；
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)（浏览器取值功能需要；较新的 Windows 通常已经安装）。

从源码构建还需要：

- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)；
- Git；
- Visual Studio 2022（可选，建议安装“.NET 桌面开发”工作负载）。

## 从源码启动

```powershell
git clone https://github.com/geniusjunmin/NewDesk.git
cd NewDesk
dotnet restore NewDesk.sln
dotnet build NewDesk.sln -c Release
dotnet run --project NewDesk.csproj -c Release
```

该项目是 Windows 专用 WPF 应用，不能在 Linux 或 macOS 上直接运行。

## 快速上手

### 1. 完成首次设置

首次启动时，根据向导选择语言、主题、启动方式和需要启用的功能模块。主密码只用于本地密码库，建议使用足够长且独一无二的密码。

### 2. 使用密码库

1. 在“密码管理”中创建或解锁密码库。
2. 点击“添加密码”，填写平台、账号、密码、网址、备注或 TOTP 密钥。
3. 使用顶部搜索框过滤记录。
4. 使用行内按钮复制账号、密码或动态验证码。
5. 离开电脑时点击“锁定”，或在设置中开启自动锁定。

如果主密码丢失，已加密的数据无法由应用恢复。修改或迁移数据前请先创建备份。

### 3. 创建提醒

1. 在“提醒事项”中选择新建提醒。
2. 选择一次性、公历每年或农历每年。
3. 设置到期日期、时间和提前提醒天数。
4. 保存后，NewDesk 会在后台检查并显示通知。

### 4. 创建并应用壁纸

1. 在“桌面壁纸”页面添加图片，或选择内置壁纸。
2. 点击“编辑”，在向导模式中快速添加内容；需要精确控制时切换到图层模式。
3. 双击画布中的文字可直接编辑；拖动元素可调整位置。
4. 选择一种排版风格并点击“一键排版”，再根据需要微调。
5. 点击“预览”检查最终效果，然后保存并应用到桌面。

删除壁纸时，应用会同步从轮换集合中移除该记录。多屏幕采用逐屏渲染，因此不同比例的显示器不会共用一张被拉伸的合成图。

### 5. 添加动态数据

推荐使用可公开访问、返回稳定 JSON 的 HTTPS API：

1. 在“动态信息”中添加数据源并输入 URL。
2. 让 NewDesk 分析响应格式。
3. 对 JSON 直接展开树并选择字段；对网页可切换到浏览器选择模式，在页面中点击目标数据。
4. 设置名称、前缀、后缀、数字格式和刷新周期。
5. 测试成功后保存，再到壁纸编辑器中通过“动态数据”插入。

例如，把字节数转换为 GB 并加上标题，可使用内置字节换算，也可使用安全脚本：

```json
{
  "version": 1,
  "steps": [
    { "op": "bytes" },
    { "op": "prefix", "text": "本月流量：" }
  ]
}
```

把小数乘以 100 并显示为百分比：

```json
{
  "version": 1,
  "steps": [
    { "op": "multiply", "value": 100 },
    { "op": "round", "digits": 2 },
    { "op": "format", "format": "0.00" },
    { "op": "suffix", "text": "%" }
  ]
}
```

转换脚本是受限的 JSON 操作流水线，不执行 JavaScript、PowerShell、系统命令或任意本地代码。单个脚本最多 8 KB、32 个步骤，输出最多 4 KB；正则表达式还设有长度和执行超时限制。

## 数据与安全

### 本地数据目录

| 内容 | 默认位置 |
| --- | --- |
| 设置、密码、提醒、壁纸和动态数据源 | `%AppData%\NewDesk` |
| 自定义壁纸资源 | `%AppData%\NewDesk\Wallpapers\Assets` |
| 草稿与备份 | `%AppData%\NewDesk\Drafts`、`%AppData%\NewDesk\Backups` |
| 动态数据敏感请求头 | `%AppData%\NewDesk\Secrets` |
| 日志与缩略图缓存 | `%LocalAppData%\NewDesk\Logs` |

### 保护措施

- 密码库文件由主密码加密，不以明文保存密码字段。
- 动态数据的授权头等秘密使用 Windows DPAPI 按当前用户加密，不能直接复制到其他 Windows 账户解密。
- 普通备份会排除 `Secrets/*`，避免把 API 密钥带入可移植备份包。
- 备份包含清单、文件大小和 SHA-256 校验；恢复前检查路径穿越、文件白名单和哈希。
- 数据写入使用临时文件与替换策略，尽量减少异常退出造成的文件损坏。
- 日志文件达到 5 MB 后轮转，最多保留 5 份历史日志。

动态数据功能会访问用户配置的第三方地址。添加数据源前，请确认服务条款、访问频率和数据敏感性；不要将私人令牌写入普通 URL、名称、前后缀或转换脚本，应使用敏感请求头字段保存。

## 备份与恢复

系统设置中的“数据与高级”页面可导出 ZIP 备份。备份包含：

- 应用设置；
- 加密后的密码库；
- 提醒事项；
- 壁纸配置和自定义壁纸资源；
- 动态数据源的非敏感配置；
- 数据结构版本和 SHA-256 清单。

恢复前 NewDesk 会自动创建一次恢复前备份。由于 DPAPI 密钥不会进入 ZIP，迁移到另一台电脑后需要重新填写动态数据源的敏感请求头。

## 多语言

界面资源位于 `Resources/Localization/strings.<culture>.json`，教程资源位于 `Resources/Tutorials/Localization/`。

| 语言 | Culture |
| --- | --- |
| 简体中文 | `zh-CN` |
| 繁體中文 | `zh-TW` |
| English | `en-US` |
| 日本語 | `ja-JP` |
| 한국어 | `ko-KR` |
| Français | `fr-FR` |
| Deutsch | `de-DE` |
| Español | `es-ES` |

增加新语言时，应同时更新 `Resources/Localization/languages.json`、对应界面字符串文件和教程字符串文件，并运行测试检查缺失键。

## 项目结构

```text
NewDesk/
├─ Controls/                  # 可复用 WPF 控件
├─ Converters/                # XAML 值转换器
├─ Dialogs/                   # 动态数据、壁纸等对话框
├─ Models/                    # 设置、密码、提醒、壁纸和动态数据模型
├─ Resources/
│  ├─ Localization/           # 8 种语言的界面资源
│  ├─ Tutorials/              # 教程定义及本地化资源
│  ├─ Wallpapers/             # 内置 4K 壁纸及授权说明
│  └─ WebCapture/             # 浏览器选择与 DOM 提取脚本
├─ Services/
│  ├─ DynamicData/            # 数据源获取、校验、缓存与展示
│  ├─ Security/               # DPAPI 密钥存储和网络端点分类
│  ├─ Tutorials/              # 教程编排、目标定位与进度
│  └─ WebCapture/             # API/HTML/浏览器数据发现
├─ Themes/                    # 亮色、暗色和共享样式资源
├─ Views/                     # 主功能页面
├─ NewDesk.Tests/             # xUnit 回归测试
├─ NewDesk.csproj
└─ NewDesk.sln
```

## 构建与测试

运行完整 xUnit 测试：

```powershell
dotnet test NewDesk.sln -c Release
```

运行应用内自动化检查：

```powershell
dotnet run --project NewDesk.csproj -c Release -- --test
```

GitHub Actions 在 Windows 最新镜像上执行还原、Release 构建、xUnit 测试和应用内自动化检查。涉及 UI 的改动仍建议在真实 Windows 桌面上手动检查以下场景：

- 100%、125%、150% DPI；
- 单屏、横竖混合多屏；
- 简体中文、英语、德语等不同文本长度；
- 亮色、暗色和跟随系统主题；
- 托盘双击、快捷键和命令面板；
- 壁纸预览、保存、应用、轮换和动态刷新。

## 参与开发

提交改动前建议：

1. 保持业务逻辑在 `Services/` 中可独立测试，避免把数据处理全部放入窗口事件；
2. 新增界面文字时同步补全 8 份本地化资源；
3. 修改壁纸渲染时同时验证编辑器预览、最终预览和桌面输出；
4. 修改数据结构时提供向后兼容默认值或迁移步骤；
5. 不要提交 `bin/`、`obj/`、`.vs/`、日志、真实密码、令牌或用户数据；
6. 提交前运行 Release 测试，并确认 `git status` 中只有预期文件。

## 壁纸资源与授权

内置壁纸仅使用经核验的 CC0、公共领域或专为 NewDesk 生成并由项目所有者作 CC0 授权的资源。每张图片的来源、作者、许可证和校验信息见 [Resources/Wallpapers/LICENSES.md](Resources/Wallpapers/LICENSES.md)。

仓库当前未提供适用于应用源代码的根级 `LICENSE` 文件。因此，壁纸资源的 CC0/公共领域状态不代表应用源代码也采用相同许可；在复制、分发或二次发布源代码前，请先取得项目所有者许可。

---

NewDesk 2.5.0 · 让桌面信息更清晰，让常用事务更顺手。
