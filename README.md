# 天气桌宠

一只会随天气换装的 Windows 像素桌宠。

![九款像素天气桌宠](docs/weather-styles.png)

## 使用方法

双击 `SnowflakePet.exe`，桌宠会出现在屏幕右下角，默认大小为 75%。

- 右键打开 **自定义样式**，可手动选择晴天、晴间多云、阴天、下雨、雷雨、下雪、雾天、晴夜和多云夜。
- 右键打开 **天气模式 → 跟随实时天气**，桌宠会根据所选城市的天气自动换装。默认城市是北京，可在同一菜单里搜索并更改。
- 在 **天气模式 → 数据源** 里切换 Open-Meteo 或中央气象台。中央气象台每 5 分钟查询一次，Open-Meteo 每 15 分钟查询一次。菜单会分别显示数据时刻和桌宠最近检查的时间。两个数据源分别记住各自选过的城市。
- 左键点击触发粒子效果。晴天和晴间多云的太阳、下雪款的雪花会短暂加速旋转。
- 按住桌宠拖动可改变位置。右键可调节大小、切换置顶或退出。

## 从源码构建

在装有 .NET Framework 4.8 或更高版本的 64 位 Windows 上，从仓库根目录运行以下命令。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ".\源码\Build.ps1"
```

构建完成后，在仓库根目录打开 `SnowflakePet.exe`。

## 天气数据与许可

实时天气和城市搜索需要联网。城市、模式和数据源设置保存在本机。

- Open-Meteo 根据城市坐标提供当前天气，数据采用 CC BY 4.0，地名数据源为 GeoNames。 [Open-Meteo 天气接口](https://open-meteo.com/en/docs) · [城市搜索接口](https://open-meteo.com/en/docs/geocoding-api) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) · [服务条款](https://open-meteo.com/en/terms)
- 中央气象台通过官网的城市站点提供实况。发布时间以站点返回值为准。 [中央气象台官网](https://www.nmc.cn/) · [网站声明](https://m.nmc.cn/publish/cms/view/722665831f0a4e98800c41e691444963.html)

本项目源码采用 [MIT 许可证](LICENSE)。
