# StringGoo 汉化说明

基于官方 0.20.3 源码（GitHub `DuongVuThe/KKS_IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin` 的 `0.20.3` tag）的中文汉化版。

- 上游版本：0.20.3（与已发布的 release DLL 行为一致，仅界面文本中文化，未改任何逻辑/存档字段/参数名）
- 翻译方式：`zh_map_a/b/c.tsv`（字符串字面量对照，`原文<TAB>译文`）+ `zh_patches.tsv`（多字符串拼接行的整行替换），由 `apply_zh.py` 应用到干净的上游源码上
- 上游出新版时：解压新版源码 → 更新 TSV（diff 新增字符串）→ 重跑 `apply_zh.py`（脚本内路径写死为 `.temp\stringgoo_src_0203` 与 `.temp\stringgoo_zh`，按需修改）→ 把游戏 DLL 放进 `StringGoo/lib/` 后 `dotnet build -c KKS`
- 部署：编出的 `bin/KKS_IHate...dll` 直接覆盖 `BepInEx/plugins/` 同名 DLL（文件名必须一致）
- 本机已将 `GameLib` 所需游戏 DLL 留在 `.temp\stringgoo_zh\lib\`（不入库），编译时可用 `-p:GameLib` 指向

## 翻译豁免（重要）

游戏里的 XUnity.AutoTranslator（ja→en）会拦截 IMGUI 界面文字并把界面机翻回英文。豁免方式是把它加入 `AutoTranslatorConfig.ini` 的 `BlacklistedIMGUIPlugins`（分号分隔）：

```
BlacklistedIMGUIPlugins=KKS_BellyDeform;IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
```

判断依据（反编译 XUA Core DLL）：`IMGUIBlocker.BlockIfConfigured` 会按程序集名匹配黑名单，对插件 `GUI.Window` 的绘制回调（`GooWindow.Draw`）打补丁，绘制期间 `DisableAutoTranslator()`，因此窗口内全部文字不再被翻译。日志出现 `Attempting to hook ...GooWindow.Draw to disable translation in window.` 即生效。

> AI生成
