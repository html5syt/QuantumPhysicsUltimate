# Quantum Physics

## 如何使用

1. 安装仓库里的apks
2. 打开游戏，进入主界面一次
3. 进入 `Android/data/com.civitas.quantumphysics/files/`，用仓库里的 `Preference-cracked.encyrpted` 重命名为 `Preference.encrypted` 替换原有文件
4. **重要**：立刻禁止游戏联网，否则服务端会发现数据异常并覆盖掉本地存档，也可使用reqable等工具拦截`http://physics-api-cn.netlogoweb.org/Users/Authenticate`和`http://physics-api-cn.netlogoweb.org/Users/ReceiveBonus`请求。
5. 重新打开游戏，你应该可以正常使用了

## 如何制造`Preference-cracked.encyrpted`

1. 用Burpsuite Professional 2026.3.3打开工程文件
2. 参照网上教程使手机app流量经过Burpsuite
3. 打开游戏，此时Burpsuite会捕获到游戏的网络请求并自动替换
4. 完成后断网，复制`Preference.encrypted`即可