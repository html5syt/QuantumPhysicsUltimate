# QuantumPhysics 存档与签到奖励链路分析

## 结论

这款游戏的“签到领 Gold 并写入本地存档”不是靠本地直接累加货币完成的，而是走一条“活动领奖 -> 服务端返回用户包 -> 客户端把整个用户包灌回存储 -> 加密落盘”的链路。

核心点有两条：

1. 签到领奖入口会先发起服务请求，奖励结果由服务端返回。
2. 客户端在启动处理阶段把返回的 `UserPackage` 直接写回 `APIStorage.Current`，随后通过 `CacheManager` 加密保存到 `Application.persistentDataPath` 下。

## 签到奖励链路

用户点击签到/领奖时，`Quantum.UI.Activities.DialogActivity.ReceiveBonus` 会进入 `Quantum.Intermediates.ActivityLogic.ReceiveBonus`。这里不是直接改本地 Gold，而是构造请求体并调用 `APIManager.Request`，把活动 ID、索引和统计信息发给后端。

后端返回的内容会进入 `Quantum.Intermediates.UserLogic.HandleStartup`，这个函数里能直接看到它调用了 `Quantum.Intermediates.APILogic.ReadUserPackage`。这一步是关键闭环：`HandleStartup` 不负责自己算金币，而是把服务端给回来的用户包交给存储层处理。

`APILogic.ReadUserPackage` 的实际行为是：

- `APIStorage.Current.User = Package.User`
- `APIStorage.Current.Statistic = Package.Statistic`
- `APIStorage.Current.Backpack = Package.Backpack`
- `APIStorage.Current.UserToken = Package.UserToken`
- 更新同步时间 `LastSynchronization`
- 如果有 `Package.Bonuses` 且允许显示，则走 UI 奖励展示回调

也就是说，Gold 的变化主要来自服务端返回的 `Package.User`，客户端做的是“整体替换/同步”，不是本地 `+= Gold`。

## 本地存档位置

本地存档根路径来自 `UnityEngine.Application.persistentDataPath`，并在 `Quantum.Core.InteractionManager.OnEnable` 里传给 `APIManager.Initialize`。

初始化后，`APIManager` 会创建 `CacheManager`，而 `CacheManager` 负责把存储内容写回磁盘。当前已确认的保存链是：

`Application.persistentDataPath` -> `CacheManager` -> 加密 JSON -> 文件落盘

因此，真正的本地存档就在 `persistentDataPath` 下面，由 `CacheManager` 拼接出的路径保存。不是 `PlayerPrefs` 主导的存档体系，`PlayerPrefs` 更像是 SDK/分析用途的辅助写入。

## 加密方式

存档内容不是明文 JSON，而是加密后再写盘：

- `CacheManager.WriteJson` 在启用加密时会调用 `AESEncryption`
- `AESEncryption` 使用 `RijndaelManaged` 和 `CryptoStream`
- 最终结果会经过 Base64 处理，再写入文件

所以如果直接打开本地存档文件，通常不会看到可读的明文结构。

## 你要找的“Gold 写回”怎么发生

更准确地说，客户端并没有在某个地方发现一条显式的 `User.Gold += xxx` 本地语句。当前证据表明它的逻辑是：

1. 签到领奖请求发送到服务端。
2. 服务端返回一个更新后的 `UserPackage`。
3. `APILogic.ReadUserPackage` 把 `Package.User` 直接写入 `APIStorage.Current.User`。
4. `APIManager.SaveSettings` 触发存储保存。
5. `CacheManager` 把更新后的内容加密后写到 `persistentDataPath` 下。

因此，Gold 更像是被服务端同步回来的用户字段，而不是完全靠本地逻辑生成。

## 备注

- `HandleStartup` 里还能看到“登录过期，切换为匿名用户”的分支，说明未登录/匿名状态下依然会走这套存储同步逻辑。
- `Package.Bonuses` 的作用更偏向奖励展示和附加奖励项同步，不是唯一的 Gold 来源。

## 结论摘要

最重要的闭环是：签到领奖 -> 服务端返回 `UserPackage` -> `ReadUserPackage` 更新 `APIStorage.Current.User` -> `CacheManager` 把加密存档写入 `persistentDataPath`。