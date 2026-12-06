# 柒嘿指针 · Qihei Cursor

一套能换配色的 Windows 鼠标指针：17 个角色全部矢量重绘，大小随便拖，点下去有特效，主指针还能跑彩虹。

以柒嘿（黑猫）为主题的 Windows 光标美化工具，单文件 WPF + GDI+，绿色免安装。

![界面](预览/界面预览.png)

## 特性

- **17 种光标角色** — 箭头 / 手型 / 文本 / 忙 / 后台 / 精确选择 / 调整大小全方向 / 禁止 / 帮助 / 笔 / 十字 / 图钉 / 人形，统一视觉：纯黑主体 + 极淡描边。
- **在线皮肤（Sweezy）** — 内置 15 套 sweezy-cursors.com 的黑系光标包，点一下就下载应用，只换箭头与手型；也可以粘贴任意 Sweezy 光标页链接安装。
- **8 套配色** — 柒嘿墨 / 朱砂 / 深海 / 琥珀 / 樱花 / 青瓷 / 夜紫 / RGB 炫彩，一键整套换色。
- **RGB 炫彩** — 主指针与手型变成 24 帧色相流动的动画光标。
- **4 款点击特效** — 光环 / 爪印 / 星芒 / 涟漪，颜色可跟随主题或单独指定。
- **大小无极调节** — 20–128 px 滑块，停手自动重新生成并应用。
- **原生动画光标** — `.ani` 格式：忙=漏沙、后台=旋转、准星=呼吸，系统自己播，不额外开窗口。
- **开机自启** — 写 `HKCU` Run 项，无需管理员权限。
- **自动更新** — 启动时静默检查 GitHub Release，一键下载替换重启。
- **一键还原** — 首次应用自动备份原指针，随时还原。

## 使用

1. 下载 [Releases](https://github.com/xiaowu-fox/qihei-cursor/releases) 里的 `Qihei-Cursor-v1.6.0.zip`，解压。
2. 双击 `柒嘿指针.exe`。
3. 拖滑块选大小 → 点「设置」挑配色和特效 → 点「应用柒嘿指针」。

关闭窗口只是最小化到任务栏，点任务栏按钮即恢复；右下角托盘也有猫头图标（Win11 可能折叠进 ^）。退出走托盘右键菜单。点击特效需要程序在后台运行。

## 截图

| 设置面板 | 在线皮肤 |
|---|---|
| ![设置](预览/设置面板.png) | ![皮肤](预览/在线皮肤.png) |

| RGB 炫彩 | 点击特效 |
|---|---|
| ![RGB](预览/RGB炫彩.png) | ![特效](预览/点击特效.png) |

| 光标集（深色底） | 光标集（浅色底） |
|---|---|
| ![深](预览/光标集_深色底.png) | ![浅](预览/光标集_浅色底.png) |

## 原理

指针通过写入 `HKCU\Control Panel\Cursors` 并广播 `SPI_SETCURSORS` 生效，不注入、不叠窗口，关掉程序效果依然保留。

点击特效是最上层「完全透明、鼠标可穿透」的画布层，全局鼠标钩子取落点，WPF 绘制扩散动画，不抢焦点、不进 Alt+Tab、空闲时定时器停跑。

## 从源码构建

需要 .NET Framework 4.x 自带的 `csc.exe`，无需 Visual Studio：

```powershell
.\build.ps1
```

源码为单文件 `Program.cs`（C# 5 语法，兼容旧版 csc）。

## 文件位置

- 生成的光标：`%APPDATA%\QiheiCursor\cursors\s{尺寸}\`
- 原指针备份：`%APPDATA%\QiheiCursor\backup.txt`
- 设置：`%APPDATA%\QiheiCursor\cfg.txt`

卸载：先点「还原默认」，再删 `%APPDATA%\QiheiCursor` 和 exe。

## 参考与致谢

- [Cursor Selector](https://github.com/ful1e5/Cursor-Selector)（MIT）— 产品形态：角色并排预览、一键应用/还原、便携不驻留
- [Bibata Cursor](https://github.com/ful1e5/Bibata_Cursor)（GPL-3.0）— 光标形态：多尺寸方案、深色主体 + 细白描边
- 动画与更新机制沿用同作者的 [柒嘿打字猫](https://github.com/xiaowu-fox/qihei-typing-cat)

所有角色图形为自行矢量绘制，未使用上述项目素材。

## 许可

MIT
