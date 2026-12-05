# 天气桌宠

一只会随天气换装的 Windows 像素桌宠。太阳慢慢旋转，雨滴和冰晶向下飘落，点击雷雨款会让闪电从云层前方自上而下逐段出现。

![九款像素天气桌宠](docs/weather-styles.png)

## 使用方法

双击 `SnowflakePet.exe`，桌宠会出现在屏幕右下角，默认大小为 75%。

- 右键打开 **自定义样式**，可手动选择晴天、晴间多云、阴天、下雨、雷雨、下雪、雾天、晴夜和多云夜。
- 右键打开 **天气模式 → 跟随实时天气**，桌宠会根据所选城市的天气自动换装，每 15 分钟刷新一次。默认城市是北京，可在同一菜单里搜索并更改。
- 左键点击触发粒子效果。晴天和晴间多云的太阳、下雪款的雪花会短暂加速旋转。
- 按住桌宠拖动可改变位置。右键可调节大小、切换置顶或退出。

## 从源码构建

在装有 .NET Framework 4.8 或更高版本的 64 位 Windows 上，从仓库根目录运行以下命令。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ".\源码\Build.ps1"
```

构建完成后，在仓库根目录打开 `SnowflakePet.exe`。

## 天气数据与许可

实时天气和城市搜索需要联网。查询使用所选城市的坐标，城市和模式保存在本机。天气服务由 Open-Meteo 提供，数据采用 CC BY 4.0。地名数据源为 GeoNames。 [Open-Meteo 天气接口](https://open-meteo.com/en/docs) · [城市搜索接口](https://open-meteo.com/en/docs/geocoding-api) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)

本项目采用 [MIT 许可证](LICENSE)。使用 Open-Meteo 托管接口时适用其服务条款。 [Open-Meteo 服务条款](https://open-meteo.com/en/terms)
