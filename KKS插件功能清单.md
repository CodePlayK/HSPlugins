# Koikatsu Sunshine（KKS）BepInEx 插件功能清单

> 扫描路径：`D:\Games\[ScrewThisNoise] Koikatsu Sunshine EX BetterRepack R11\BepinEx\plugins`
> 扫描时间：2026-12-24　共 290 个 DLL（含依赖库、翻译后端），其中功能插件约 240 个
> 说明：表中「目录」写「根」＝插件根目录；其余为该目录下的子文件夹

---

## 一、基础框架与前置库

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| KKSAPI | 根 | 插件 API 核心库。统一封装角色 / Maker / Studio / H 场景 / 存档接口，几乎所有 `KKAPI.*` 系插件都依赖它 |
| KKSAPI.NativeHelper | 根 | KKSAPI 的原生辅助 DLL，用于直接调用游戏内部函数（绕过托管层限制） |
| LitJSON | 根 | JSON 解析库，供各类插件读写配置/数据 |
| KKS_ExtensibleSaveFormat | KKS_BepisPlugins | 扩展存档格式。允许插件把自己的数据写进角色卡 / 服装卡 / 场景文件（绝大多数插件的数据都靠它落盘） |
| KKS_Sideloader | KKS_BepisPlugins | 加载 `zipmod` 模组包；同时负责 Mod 资源 ID 重映射（插件数据跨卡兼容的关键） |
| KKS_ConfigurationManager | KKS_BepisPlugins | F1 呼出的插件设置界面（游戏内 GUI 配置面板） |
| ConfigurationManager | ConfigurationManager | 同上，独立版本（与上面重复安装，实际生效其一） |
| KKS_SliderUnlocker | KKS_BepisPlugins | 解锁滑条取值范围，让捏人滑条可以超出原版上下限 |
| KKS_InputUnlocker | KKS_BepisPlugins | 解锁输入限制（如部分界面禁止输入/拖动的限制） |
| ICSharpCode.SharpZipLib | KKS_BepisPlugins | zipmod 解压依赖库 |
| KKS_ShalltyUtils | 根 | Shallty 的公共库，为 Overlay / StudioOverlayManager / SceneEffects 系列提供底层支持 |
| KKS_GeBoCommon | GeBo_Plugins | GeBo 系列插件的基础库（翻译/缓存相关公共代码） |
| KKS_IDHIUtils | IDontHaveIdea | IDHI 系列插件的基础库 |
| KKS_IDHIStore | IDontHaveIdea | IDHI 系列的数据存储层 |
| RuntimeUnityEditor（3 个 DLL） | RuntimeUnityEditor | 运行时 Unity 编辑器：游戏内查看场景树、组件、字段并当场改值，调试/排错神器（`mcs.dll` 为附带脚本编译器） |
| KK_FinalIK | IKAmplifier / KKS_VR | RootMotion FinalIK 库（IK 插件与 VR 插件共用） |
| StirlingLabs.Assimp.Net | AssetImport | 模型格式解析库，支持 fbx/obj/gltf 等外部模型导入 |

## 二、Timeline 与动画

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| Timeline | 根 | 动画时间线主插件。Ctrl+T 打开，轨道式编排角色/物件/相机/材质/表情等关键帧，是本仓库当前在维护的项目 |
| AnimationCurveEditor.New | 根 | Timeline 附带的曲线编辑器，按曲线而非线性方式编辑关键帧插值 |
| AutoKeyframe | 根 | 自动关键帧：在 Timeline 开播/编辑状态下改动可插值对象时自动写入关键帧 |
| AnimationLoader | 根 | 载入外部动画（FBX、MMD 等动作）并套到角色骨骼上，可与 Timeline 联动 |
| KKS_TimelineFlowControl | KKS_Plugins | Timeline 流程控制：循环、跳转、按条件触发下一段动画 |
| KKS_TimelineVoiceControl | 根 | Timeline 语音轨控制：让语音播放/停止与时间线关键帧对齐 |
| KKSSandbox.AnimBrowser | 根 | 动画浏览器：预览并一键播放已载入的动画剪辑（沙盒式调参） |
| KKSSandbox.PoseBrowser | 根 | 姿势浏览器：缩略图浏览姿势库并直接套用 |
| TheBirdOfHermes | 根 | 音频播放 + 波形显示，可把音频拖到 Studio 与 Timeline 对齐（对口型、卡点、做 MMD 类运镜） |
| New.UnityLogicFlows | 根 | UnityLogicFlows 移植：节点式逻辑流编辑器，用连线方式驱动数值/动画，做程序化动作与状态切换 |
| PoseLib.KKS | 根 | 姿势库：保存、命名、分类浏览姿势并快速套用 |
| KKS_PoseQuickLoad | KKS_Plugins | 姿势快速读取（快捷键直接套用预设姿势） |
| KKS_PoseTools | KKS_Plugins | 姿势工具：镜像、复制、粘贴姿势，部分部位单独套用 |
| KKS_PoseUnlocker | KKS_Plugins | 解锁姿势限制（原本受限的姿势/关节可自由摆） |

## 三、Studio 编辑与操作

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| KKSPE | 根 | HSPE（HS 插件扩展）的 KKS 移植：对象树、对象信息面板、命令系统、骨骼重组、姿势控制等一整批 Studio 高级编辑能力 |
| KKSUS | 根 | HSUS 的 KKS 移植：Studio 快捷键、相机快捷键、通用 FK 等操作层扩展 |
| TOHYK | 根 | Studio 移动工具窗口：自带移动/旋转/缩放光标与轴心（Pivot）切换，并与 AccMover 饰品移动联动 |
| AxisUnlocker | 根 | 解锁 Studio 物件轴的移动/旋转限制（可沿任意轴、超范围变换） |
| BetterScaling | 根 | 允许对「文件夹/组」整体缩放；可选对数缩放、禁止缩放到 0、层级缩放时自动补偿大小 |
| AccMover | 根 | 饰品移动器：把饰品在槽位之间、甚至跨角色搬运，含多选搬运 |
| KKS_MoreAccessoryParents | 根 | 给饰品提供更多父级节点选项（父级下拉里出现更多骨骼/物件） |
| AAAAAAAAAAAA | 根 | 饰品骨骼层级支持：构建饰品骨骼树、按卡/服装保存与读取自定义饰品骨骼父子数据，并与饰品复制、更多父级插件联动 |
| DragAndDrop | 根 | 支持把角色卡、服装卡、场景文件直接拖进游戏窗口加载 |
| KKS_QuickAccessBox | 根 | 快速访问盒：快捷键呼出搜索框，直接搜人物/物件/动画并加载 |
| KKS_BrowserFolders | 根 | 卡片浏览器文件夹改进：按文件夹分组浏览角色卡/场景，而不是一长条平铺 |
| BetterSceneLoader | 根 | 更好的场景加载器：带缩略图与图标的场景选择窗口，加载更快 |
| KKS_StudioSceneSettings | KKS_Plugins | 场景设置扩展：背景色、雾、环境光等原本要改文件的项目做进 UI |
| KKS_StudioSceneLoadedSound | KKS_Plugins | 场景加载完成播放音效（提示音可换） |
| KKS_StudioAutoCloseLoadingSceneWindow | jim60105 | 自动关闭「场景加载中」窗口 |
| KKS_StudioWindowResize | KKS_Plugins | 调整 Studio 窗口/界面尺寸，方便小屏或超宽屏 |
| KKS_UIScalerAndWidescreenSupport | 根 | UI 缩放与宽屏支持：界面按分辨率整体缩放，适配 21:9 等宽屏 |
| HideAllUI | 根 | 一键隐藏全部 UI（干净取景/录制用） |
| KKS_StudioKeybinds | 根 | 自定义 Studio 快捷键（移动、旋转、缩放、选中、相机等） |
| KKS_StudioObjectMoveHotkeys | KKS_Plugins | 用方向键等热键微调物件位置 |
| KKS_StudioExtraMoveAxis | 根 | 额外移动轴：沿法线/局部轴等非常规方向移动物件 |
| KKS_StudioTransformOrientation | 根 | 变换坐标朝向切换（世界 / 局部 / 相机），移动旋转时按所选坐标系生效 |
| KKS_StudioNodeTweaks | 根 | 空节点/组的增强：新建、命名、层级整理等节点层微调 |
| KKS_TreeNodeNaming | 根 | 工作区节点重命名（默认只有物件名，方便整理大场景） |
| KKS_TreeNodeOrdering | 根 | 工作区节点排序（按名称/类型/自定义顺序） |
| KKS_StudioCameraObjectTweaks | 根 | 相机物件微调：相机参数面板补全、快捷操作 |
| KKS_SaveCameraObjectFov | 根 | 保存/恢复相机物件的 FOV 设定 |
| KKS_StudioItemIK | 根 | 给 Studio 物件（道具）加 IK，让道具能被手部/角色带动 |
| KKS_StudioItemSkeleton | 根 | 显示物件骨骼，便于确认绑定与关节位置 |
| KKS_StudioSkinColorControl | 根 | Studio 内直接控制角色肤色（含日晒/血色等） |
| KKS_StudioCustomMasking | KKS_Plugins | 自定义遮罩：把不需要的物件/部位在镜头里遮掉 |
| KKS_StudioImageEmbed | KKS_Plugins | 场景内嵌图片：把图片贴到场景/物件上并随场景保存 |
| KKS_StudioAccessoryNames | 2155X | Studio 里显示饰品名称（而不是一串 ID） |
| KKS_StudioMiscSearch | 2155X | Studio 各类列表加搜索框 |
| NodesConstraints | 根 | 节点约束系统：把物件绑定到角色骨骼并保持偏移，摆姿势时道具跟着手/身体走 |
| NodesConstraints 配套（同 DLL） | 根 | 支持多目标、缩放/旋转约束、约束的保存与复制 |
| ItemLayerEdit | 根 | 物件层级/渲染层编辑：调整物件的 Layer 与父子层级，解决遮挡与渲染顺序问题 |
| StudioCharaSort | 根 | 角色列表排序：按名称/添加顺序重排，方便大场景管理 |
| KKS_CharacterReplacer | 根 | 快速替换场景里的角色（换卡不丢姿势/服装设置） |
| CharaStateX | 根 | 状态复制：把角色的表情、姿势、H 状态等一键拷给另一个角色 |
| KKS_ClothCycler | 根 | 服装轮换：多套服装按设定顺序循环切换 |
| KKS_RemoveToRecycleBin | 根 | 删除卡片/场景时移入回收站而不是永久删除，误删可找回 |
| ColliderSound | 根 | 碰撞音效：给带碰撞体的物件绑定声音，接触时播放（打击、拍击类效果） |
| KKS_SceneEffectsExtended | 根 | 扩展原版「场景特效」（花瓣、光斑、粉尘等），增加更多特效类型与参数 |
| KKS_SceneEffectsPresets | 根 | 场景特效预设：一键套用整套特效配置并随场景保存 |
| KKS_ProjectorUtils | 根 | 投影器工具：把 Projector 贴到物件/角色上做光斑、阴影、图案投影 |
| KKS_VideoPlate | 根 | 视频背景板：在 Studio 里播放视频作为背景/参考，可与场景一起保存 |
| KKS_PictureInPicture | 根 | 画中画：小窗预览另一机位或游戏画面，方便对照取景 |
| KKS_ChaAlphaMask | 根 | 角色透明遮罩：用贴图控制角色哪部分可见，做「半身/被遮挡/残影」类合成 |
| KKS_Save_PostProcessingEffects | 根 | 保存/读取后期处理设置到文件，跨场景复用 |
| KKS_OverlayMods | OverlayMods | 叠加贴图（Overlay）系统：在身体、脸部、衣服上叠加多张纹理，支持多图层与遮罩 |
| KKS_StudioOverlayManager | 根 | Studio 内的 Overlay 管理面板：批量查看/开关角色的叠加贴图层 |

## 四、相机与取景

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| CameraFrameMask | 根 | 取景框遮罩：按指定画幅比例（16:9、2.35:1 等）在画面里画出构图框，并压暗框外区域 |
| MoarCamz | 根 | 一整套相机预设与运镜：数值可保存/命名/一键调用，省去反复手调 |
| OrthographicCamera | 根 | 正交相机：无透视畸变，适合等距视角、平涂立绘风和精确对齐 |
| PerspectiveX | 根 | 透视强度可调：模拟广角夸张或长焦压缩感 |
| LockOnPlugin | 根 | 锁定相机到角色或某个部位，角色移动时镜头自动跟随 |
| MoveControllerKKS | 根 | 移动控制器：H 场景中调整角色体位位置与贴合度 |
| KKS_TalkFreeCamera | 根 | 对话/剧情事件里放开相机限制，可自由取景 |
| KKS_StudioCharaLightLinkedToCamera | jim60105 | 角色主光与相机联动，镜头转到哪光就打到哪，省去逐机位补光 |
| KKS_StudioReflectFKFix | jim60105 | 修复 Studio 中 FK 反射/回写不同步的问题 |
| KKS_StudioTextPlugin | jim60105 | 在 Studio 场景里添加文字（标题、对白、水印），随场景保存 |

## 五、灯光 / 阴影 / 画质 / 后期 / 着色器

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| LightManager | 根 | 灯光管理器：多套灯光方案保存、命名、一键切换，适合固定棚拍流程 |
| LightSettings | 根 | 主光/环境光/背光等参数面板，比原版给更多可调项 |
| LightToggler | 根 | 灯光开关热键：临时关灯看剪影或对比效果 |
| LightShafts | 根 | 体积光/光柱：做出穿透窗缝、树隙的光束 |
| KKS_HLightControl | 2155X | H 场景灯光控制，单独调 H 里打光 |
| NightDarkener | 根 | 地图夜间整体变暗，把白天地图当夜景用 |
| ShadowColorSwapper | 根 | 替换阴影颜色（原版阴影偏蓝紫，可改成中性灰或自定义色） |
| BetterShadowQualitySettings | 根 | 阴影质量设置：分辨率、柔和度、投射距离等 |
| Compositor | 根 | DX11 后期合成框架：加载 shader 链做自定义后期（发光、模糊、色差等） |
| KKS_PostProcessingEffect | 根 | Post Processing Stack v2 集成：景深、Bloom、色彩分级、暗角、色调映射等一整套影视后期 |
| KKS_TwoLut | KKS_Plugins | 双 LUT 调色：同时叠加两张 LUT，做更强的风格化色调 |
| KKS_ColorCorrector | KKS_BepisPlugins | 颜色校正：修掉原版 H 场景的偏红色调，也可整体调色 |
| GraphicsSettings | 根 | 画质设置界面：分辨率、抗锯齿、阴影、贴图质量等集中管理 |
| FPSCounter | FPSCounter | 帧率显示与统计（评估插件/场景负担） |
| KKS_ObjectMap | 根 | 物件与灯光数量上限管理：解除灯光/物件被截断的问题（与其他灯光管理类插件可能冲突，可关） |
| KKS_Fix_UnlimitedMapLights | IllusionFixes | 解除地图灯光数量限制（原版超出上限的灯不亮） |
| KKS_KKPRimController | 根 | 角色边缘光（Rim Light）强度/颜色控制 |
| KKS_RimRemover | 根 | 一键去掉角色边缘光，拍干净平光的画面 |
| KKS_SkinEffects | 根 | 皮肤效果：汗、湿身、红晕、纹身等贴图与参数，可随机或分层叠加 |
| Liquid_shader_wobble | 根 | 液体着色器波动：让体液/水面表面产生流动抖动 |
| MaterialEditor | KKS_Plugins | 材质编辑器核心：改 shader、贴图、颜色与渲染属性，并把材质数据存进卡片/场景 |
| MaterialEditorClipboard | 根 | 材质复制粘贴：在物件/角色之间对拷材质属性 |
| MassShaderEditor | 根 | 批量着色器编辑：一次给多个物件/角色换 shader 或批量改参数 |
| KKS_ShaderSwapper | KKS_Plugins | 着色器替换：在内置与 Mod 的 shader 之间切换（MMD、双面、无光照等） |
| ShaderFixer | 根 | 着色器修复补丁：修旧材质在 KKS 上错色/丢失/发光异常的问题 |
| KKUSSSunshineFix | 根 | 修 KKUSS（着色器替换类插件）在 Sunshine 上的兼容问题与材质属性迁移 |
| KKS_WTFix | 根 | 旧档兼容修复：处理 KK 转 KKS 场景/卡片里的残留数据，迁移 MaterialEditor 渲染器属性、忽略越界项，避免加载报错 |
| KKS_BetterColorPicker | 根 | 颜色选择器增强：HSV/RGB 切换、屏幕吸色、最近使用色 |

## 六、角色制作（Maker）与身体参数

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| KKSABMX | 根 | Advanced Bone Mod EX：任意骨骼的缩放/位移/旋转，支持附属骨骼与饰品骨骼，是做夸张身材与自定义体型的核心 |
| MoreAccessories | 根 | 突破饰品槽上限（原版 20 槽），可挂大量饰品 |
| KKS_MakerAdditions | 2155X | Maker 界面增强：补充原版缺的滑条、按钮与分类功能 |
| KKS_MakerSearch | 2155X | Maker 各列表加搜索框（找发型/衣服/饰品不用翻页） |
| KKS_MakerRandomPicker | 2155X | 随机选择：整卡随机、分类随机、只随机某几块 |
| KKS_MakerDefaults | KKS_Plugins | 设定新角色的默认值，新建角色直接是你要的基线 |
| DefaultParamEditor | 根 | 默认参数编辑：修改游戏内置默认值（与上一个功能重叠，二选一即可） |
| KKS_SliderHighlight | 根 | 改动过的滑条高亮显示，检查捏人改动是否有遗漏 |
| KKS_MakerAcessorySlotNumbers | 根 | 在饰品列表显示槽位编号，方便对照脚本/插件配置 |
| KKS_MakerAnimatePoseToggle | 根 | 控制「姿势动画」默认开/关 |
| KKS_MakerCameraPresets | 根 | Maker 相机预设：正面/侧面/背面等一键机位 |
| KKS_EditFangs | 根 | 编辑虎牙/尖牙形态与长度 |
| KKS_ExpandMaleMaker | 根 | 扩展男性 Maker：补齐原本只有女性才有的选项 |
| KKS_BecomeTrap | 根 | 让男性角色使用女性限定服装与部件（伪娘流） |
| KKS_DynamicBoneEditor | KKS_Plugins | 在 Maker 内直接调动态骨骼参数（重力、阻尼、刚度、惯性） |
| KKS_DynamicBoneDistributionEditor | 根 | 编辑动态骨骼分布：改哪些骨骼参与物理、权重如何分配 |
| KKS_ButtPhysicsEditor | 根 | 臀部物理参数编辑（软硬、弹性、跟随） |
| KKS_BreastPhysicsController | BreastPhysicsController | 胸部物理参数控制器：软硬、弹性、抖动量、延迟等细调 |
| KKS_Bulge | 根 | 布料凸起：贴身衣物按身体形状隆起，避免平板感 |
| KKS_Pushup | KKS_Plugins | 胸罩推挤（Push-up）效果参数调整 |
| KKS_ClothingBlendShape | 根 | 用 BlendShape 驱动衣服变形，跟随身体胖瘦/肌肉变化 |
| KKS_ClothColliders | 根 | 给服装加碰撞体，减少穿模与穿插 |
| KKS_DisableHipDynamicBones | 根 | 可禁用髋部动态骨骼，解决胯部抖动/穿模 |
| KKS_FKHeightAdjustUI | 根 | FK 抬脚/落脚高度微调，让角色稳稳踩地不悬空 |
| KKS_FKIK | KKS_Plugins | FK/IK 混合控制：同一角色部分骨骼用 FK、部分用 IK |
| KKS_AdvIKPlugin | 根 | 高级 IK：手脚多目标 IK、目标点可保存随场景走 |
| KKS_EyeControl | KKS_Plugins | 眼睛统一控制：瞳孔大小、高光强度、视线方向 |
| KKS_EyeShaking | KKS_Plugins | 眼睛高光抖动，做紧张、恐惧、失神的表情细节 |
| KKS_ExpressionControl | 根 | 表情控制：多表情叠加与权重混合，支持 Timeline 关键帧驱动 |
| KKS_Ahegao | 根 | 阿黑颜：一键套用夸张表情组合（可调程度） |
| KKS_HairAccessoryCustomizer | KKS_Plugins | 头发/饰品自定义：改色、光泽、透明度、隐藏部分网格 |
| KKS_HairShadowColorControl | KKS_Plugins | 单独调整头发阴影颜色 |
| KKS_Profile | KKS_Plugins | 角色资料面板：写简介、看统计数据 |
| KKS_HeightBar | 根 | 身高对比条：两个角色并排比较身高差 |
| KKS_ForceHighPoly | KKS_Plugins | 强制高模：远处角色也用高面数模型（拍远景不糊） |
| KKS_InvisibleBody | KKS_Plugins | 隐藏身体但保留衣服与饰品，做无头/半身/局部合成 |
| KKS_RandomCharacterGenerator | KKS_Plugins | 随机角色生成器：一键生成整张随机卡 |
| KKS_RandomCoordinate | IDontHaveIdea | 随机服装搭配（按已存服装随机切换） |

## 七、服装 / 饰品 / 材质 / 卡片

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| KKS_MoreOutfits | KKS_Plugins | 增加服装格子数量（默认 7 套上限突破） |
| KKS_ClothingUnlocker | KKS_Plugins | 解锁服装的性别与类别限制（男装女穿等） |
| KKS_UnlockPlayerHClothes | 2155X | 解锁主角在 H 场景的服装限制 |
| KKS_CoordinateLoadOption | jim60105 | 载入服装时可选只载入哪几部分（衣服/饰品/材质分开勾选） |
| KKS_StudioCharaOnlyLoadBody | jim60105 | Studio 只载入角色身体（不带衣服/饰品），做替换与合成 |
| KKS_StudioTransgenderLoading | jim60105 | 跨性别读取：男卡当女角色读、女卡当男角色读 |
| KKS_AccessoryClothes | KKS_Plugins | 把饰品当衣服用：受衣服状态控制、能被脱掉 |
| KKS_AccessoryQuickRemove | KKS_Plugins | 饰品右键快速移除 |
| KKS_ClothesToAccessories | KKS_Plugins | 把衣服部位转成饰品（衣服与饰品互换） |
| KKS_AccessoriesToStudioItems | KKS_Plugins | 把角色饰品转成 Studio 独立物件（可单独摆位/受 Timeline 控） |
| KKS_ItemBlacklist | KKS_Plugins | 物品/饰品黑名单：在列表里藏掉不要的东西 |
| KKS_ListOverride | KKS_Plugins | 列表覆盖：自定义顺序、隐藏、合并列表 |
| KKS_CopyChaBodyMat | 根 | 复制角色身体材质到其他角色或服装 |
| KKS_UncensorSelector | KKS_Plugins | 去码选择器：选择身体/生殖器模型，支持 Mod 自定义身体 |
| ModBoneImplantor | 根 | 骨骼植入器：把 Mod 自带的骨骼装进角色，配合自定义身体/道具 |
| KKS_Accessory_States | 根 | 饰品状态：按 Maker / Studio / H 等状态自动显示或隐藏指定饰品 |
| KKS_AmazingNewAccessoryLogic | 根 | 饰品逻辑增强：复制、重置、跨角色借鉴饰品设置 |
| KKS_AmazingNewBoneLogic | 根 | 骨骼逻辑增强：骨骼设置的复制、重置与跨角色应用 |

## 八、H 场景与玩法

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| KKS_HSceneOptions | 根 | H 场景选项总开关：脱衣、体液、反应、镜头等一批原版隐藏项 |
| KKS_HSceneOptionsVR | 根 | 上面那套选项的 VR 适配版 |
| KKS_GameplayMod | 根 | 玩法调整：角色槽上限、H 经验判定方式、快速移动耗时、强制插入、男性/伪娘插入限制等 |
| KKS_Pregnancy | 根 | 怀孕系统：腹部随时间与状态变化 |
| KKS_PregnancyPlus | 根 | 怀孕系统增强版：更多参数、体型兼容与外观细节 |
| KKS_BetterSquirt | 根 | 潮吹表现增强：量、力度、轨迹可调 |
| KKS_BirbExGauge | 根 | 兴奋度/快感计量条（Birb's Excitement Gauge），可只对女性或关闭男性 |
| KKS_MoanSoftly | 根 | 柔化并压低娇喘音量，长时间使用不至于刺耳 |
| KKS_Kokyu | 根 | 呼吸动作控制：胸腹起伏的幅度与速度，做静帧待机、睡眠、喘息的微动 |
| KKS_LewdCrestX | 根 | 淫纹/经验纹章系统：按经验累积显示不同纹样，并影响 H 反应 |
| KKS_PantyFairy | 根 | 主游戏「内裤精灵」：触摸内裤/衣服的互动玩法 |
| KKS_ClothingStateMenu | ClothingStateMenu | H 场景里的衣服状态菜单：逐件穿/脱/半脱 |
| KKS_BetterPenetration | BetterPenetration | 插入物理修正：碰撞贴合与穿透处理 |
| KKS_Studio_BetterPenetration | BetterPenetration | 上面插件的 Studio 版本（在场景摆位时同样生效） |
| KKS_Colliders | KKS_Plugins | 给角色加物理碰撞体，供物理交互与碰撞音效使用 |
| KKS_Subtitles | KKS_Plugins | 语音字幕显示（H 与对话场景按语音出字幕） |
| KKS_FreeHRandom | KKS_Plugins | Free H 随机角色/随机搭配 |
| KKS_HCharaAdjustment | KKS_Plugins | H 场景角色位置微调：左右、高低、前后贴合 |
| KKS_AnimationOverdrive | KKS_Plugins | 加速动画过渡，让动作切换更利落 |
| KKS_MaleJuice | KKS_Plugins | 男性汁液效果（量、表现） |
| KKS_FadeAdjuster | KKS_Plugins | 调整场景淡入淡出时长（默认黑屏太久可缩短） |
| KKS_Boop | KKS_Plugins | 点击角色头部/脸颊时的反应音效（boop） |
| FreeHDefaults | 根 | 设定 Free H 的默认选项（进入即按你的偏好） |
| KKS_Autosave | KKS_Plugins | 自动保存：Maker / Studio / H 场景定时存盘，防崩溃丢进度 |
| KKS_CharaMakerLoadedSound | KKS_Plugins | 读卡完成提示音 |

## 九、系统 / 修复 / 工具 / 汉化

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| BepInEx.CatchUnityEventExceptions | 根 | 捕获 UnityEvent 回调异常，避免一个插件报错连带整套 UI 失效 |
| BepInEx.EnableFullScreenToggle | 根 | 恢复 Alt+Enter 全屏切换 |
| BepInEx.EnableResize | 根 | 允许窗口自由拉伸缩放 |
| BepInEx.IMGUITextCursorFix | 根 | 修 IMGUI 输入框中文输入时光标错位/输入法异常 |
| BepInEx.InputHotkeyBlock | 根 | 光标在输入框时屏蔽游戏热键，防止打字时误触发功能 |
| BepInEx.MessageCenter | 根 | 日志消息中心：插件提示统一显示在角落，便于排查 |
| BepInEx.MuteInBackground | 根 | 切到后台自动静音 |
| BepInEx.OptimizeIMGUI | 根 | IMGUI 性能优化，插件面板很多时可明显减少掉帧 |
| KKS_CheatTools | 根 | 作弊/调试工具：改数值、解锁内容、快速跳转场景 |
| KKS_ADVeditor | 根 | ADV 剧情命令编辑器：查看并编辑对话事件流（做剧情/改台词） |
| KKS_Autostart | 根 | 跳过开场动画，直接进指定模式（Maker / Studio） |
| TitleShortcuts | 根 | 标题画面快捷键，一键进 Maker 或 Studio |
| KKS_ResetRotationFix | 根 | 旋转重置修复：按住设定键点重置，必定回到 0,0,0 |
| KKS_ObjImport | 根 | 导入 OBJ 模型到 Studio（带材质与缩放调整） |
| KKS_AssetImport | AssetImport | 导入外部模型（fbx/gltf 等多格式，基于 Assimp） |
| KKS_MoreShopItems | 根 | 商店出现更多可购物品 |
| RSkoi_ComponentUtil | 根 | 组件工具：查看/复制/粘贴 Unity 组件与属性值，把一个物件的组件配置整体搬到另一个物件，做批量复用与调试 |
| KKS_IKAmplifier | IKAmplifier | IK 增强：让 IK 链更平滑自然、减少抖动 |
| KKS_IKAmplifier.VR | IKAmplifier | 上面插件的 VR 版（VR 手部 IK 用） |
| KKS_Screencap | KKS_BepisPlugins | 截图：热键高分辨率截图，可去掉 UI |
| KKS_BGMLoader | KKS_BepisPlugins | 自定义 BGM：替换/追加背景音乐 |
| VideoExport | VideoExport | 把 Studio 动画导出为 mp4（可设分辨率、帧率、码率、音轨） |
| KKS_TextResourceRedirector | TranslationTools | 文本资源重定向：让译文/替换文本覆盖游戏原文，汉化链路的核心 |
| XUnity.AutoTranslator（含 Core / ExtProtocol） | XUnity.AutoTranslator | 实时自动翻译：抓取游戏文本调用翻译后端，并把译文缓存复用 |
| KKS_TranslationHelper | GeBo_Plugins | 翻译辅助：批量提取/校对/写入译文 |
| KKS_TranslationCacheCleaner | GeBo_Plugins | 翻译缓存清理：删掉无效/过期条目，减小缓存、提升命中率 |
| XUnity.ResourceRedirector | XUnity.ResourceRedirector | 资源重定向框架：Mod 用它替换/注入游戏资源（大量 Mod 的依赖） |

## 十、IllusionFixes 修复组件（25 项）

| 组件 | 功能说明 |
| --- | --- |
| KKS_Fix_CameraMaskResize | 相机遮罩（黑边/取景遮罩）随窗口尺寸正确缩放 |
| KKS_Fix_CameraTarget | 修相机目标点错位（镜头漂移、对不准角色） |
| KKS_Fix_CharacterListOptimizations | 角色列表性能优化，大场景卡顿减少 |
| KKS_Fix_DataCorruptionFixes | 防存档/卡片数据损坏（写入更安全） |
| KKS_Fix_DynamicBones | 修动态骨骼初始化与更新异常（抖动、炸骨） |
| KKS_Fix_ExpandShaderDropdown | 展开着色器下拉框，全部 shader 可见可选 |
| KKS_Fix_Eyebrows | 修眉毛显示/层级错误 |
| KKS_Fix_FaceShadows | 修脸部阴影异常（脏脸、阴影块） |
| KKS_Fix_GarbageTruck | 修「垃圾车」相关资源/场景逻辑问题 |
| KKS_Fix_GuideObjects | 修引导物件（选中框、操作手柄）的显示与残留 —— 与 Studio 框选、选中异常有关，排查 BoxSelect 类问题时要留意 |
| KKS_Fix_HairShadows | 修头发阴影（发黑、发影错位） |
| KKS_Fix_Heterochromia | 修异色瞳（左右眼颜色串色） |
| KKS_Fix_InvalidSceneFileProtection | 无效场景文件保护：坏档不再直接崩游戏 |
| KKS_Fix_LoadFileLimited | 修载入文件数量限制（卡片多了不再被截断） |
| KKS_Fix_MainGameOptimizations | 主游戏性能优化 |
| KKS_Fix_MakerOptimizations | Maker 性能优化 |
| KKS_Fix_ManifestCorrector | 修正 zipmod manifest 的格式错误，减少加载失败 |
| KKS_Fix_NullChecks | 增加空引用保护，减少崩溃 |
| KKS_Fix_PersonalityCorrector | 修性格数据错误（性格不明、行为异常） |
| KKS_Fix_PoseLoad | 修姿势读取失败/错位 |
| KKS_Fix_ResourceUnloadOptimizations | 资源卸载优化，长时间运行内存不涨 |
| KKS_Fix_SettingsVerifier | 设置文件校验修复（配置损坏自动纠正） |
| KKS_Fix_ShowerAccessories | 修淋浴时饰品异常（消失、错位） |
| KKS_Fix_StudioOptimizations | Studio 性能优化 |
| KKS_Fix_UnlimitedMapLights | 解除地图灯光数量限制 |

## 十一、VR

| 插件 | 目录 | 功能说明 |
| --- | --- | --- |
| KKS_MainGameVR | KKS_VR | 主游戏（本体剧情/H）VR 支持 |
| KKS_CharaStudioVR | KKS_VR | CharaStudio 的 VR 支持：头显视角摆位、手柄操作 |
| VRGIN_OpenXR / Unity.XR.* / UnityEngine.XR.* / WindowsInput | KKS_VR | VR 运行时与输入依赖库（OpenXR、XR 管理、手柄输入） |

## 十二、翻译后端（XUnity.AutoTranslator\Translators）

| 后端 | 说明 |
| --- | --- |
| GoogleTranslate / GoogleTranslateCompat / GoogleTranslateLegitimate | 谷歌翻译（不同接口实现） |
| BingTranslate / BingTranslateLegitimate | 必应翻译 |
| DeepLTranslate | DeepL 翻译（质量高，需要密钥） |
| BaiduTranslate | 百度翻译（国内网络更稳） |
| PapagoTranslate | Papago（韩系引擎） |
| YandexTranslate | Yandex 翻译 |
| WatsonTranslate | IBM Watson 翻译 |
| LingoCloudTranslate | 彩云小译 |
| CustomTranslate / ezTransXP / LecPowerTranslator15 | 自定义/本地日文翻译器接口 |
| FullNET 子目录（含 Newtonsoft.Json、Http.ExtProtocol 等） | 上述翻译器的 .NET 协议组件与依赖 |

## 十三、本机当前特殊状态（重要）

| 项目 | 状态与说明 |
| --- | --- |
| Timeline.dll | 你本地的修改版（移除轨道关键帧 hover tooltip 等），已编译安装到游戏 |
| KKS_PapapaAudio.dll / KKS_BellyDeform.dll | 本自研插件（HSPlugins 仓库 PapapaAudio.KKS / BellyDeform.KKS 工程编译）。BellyDeform：小腹凸起顶点形变（bind 空间圆柱位置场，body+衣物同步，圆角矩形平台轮廓=圆柱平顶撑起，上缘高度/下延范围独立可调，下延最远 45cm 可到大腿根部，圆滑度控制边缘过渡带 0 硬圆柱~1 缓坡圆顶，根部收缩 Tuck 把凸起与身体交界的一圈朝凸起横截面圆心径向捏入(不动正常身体)，过渡平滑 Blend 控制凸起向外渐隐进正常身体的裙边宽度，锚点高度 -30~+25cm，Timeline 十参数轨道 Belly Amount/Width/Height/Drop/Roundness/Tuck/Blend/OffsetY/Sag/Dir，每条滑条带单项复位按钮，支持自定义预设保存/读取/删除(BepInEx\config\BellyDeform_presets\名称.txt)，B 键面板，启用时自动抑制 Pregnant+ 并在关闭后恢复） |
| KKS_StartupWindowSize.dll | 本自研插件（HSPlugins 仓库 StartupWindowSize.KKS 工程编译）。KKS 工作室启动时窗口大小：F1 菜单 → KKS_StartupWindowSize → Startup window 分组，含 Enable（开关）、Window width、Window height、Center window（居中到当前显示器工作区）；进入 StudioStart / Studio 场景后按配置调 Screen.SetResolution(窗口模式) 并居中，避开 Init 场景 setup.xml 的分辨率设置；F1 里改数值立即生效并写入 BepInEx\config\com.codeplayk.startupwindowsize.cfg，下次启动沿用；默认 1920x1080，范围 320~7680 × 240~4320 |
| KKS_PpeTimeline.dll | 本自研插件（HSPlugins 仓库 PpeTimeline.KKS 工程编译）。给 PPE（KKS_PostProcessingEffect / PostProcessingEffectsV3 4.5）的景深接上 Timeline 轨道：左侧分组「PPE」，6 条全局轨道（无需选中对象，关键帧随场景卡存 Timeline 扩展数据）：PPE DOF Focus Distance（0.1–100）、DOF Aperture（0.05–32）、DOF Focal Length（1–300）、DOF Max Blur Size（0–3 枚举取整）、DOF Enable（0/1，≥0.5 开）、DOF Focus Target。Focus Target 关键帧值：0=不锁定（回退 Focus Distance 轨 / PPE 原设置）、-1=相机注视点 cameraCtrl.targetObj、-2=离画面中心最近的角色、>0=场景对象 dicKey+1（Studio 选中单个对象后点「用当前值打关键帧」写入）；目标被删/隐藏/无相机时保持当前焦点并拦截 Focus Distance 轨；相邻两帧为不同有效目标时按曲线 factor 在两者相机距离间插值（平滑拉焦），同目标则持续跟踪。写入直接 Override 全局 PostProcessVolume 的 PPv2 DepthOfField（不写 PPE 配置、不落盘），Timeline 回调只记本帧值，统一在插件 LateUpdate 写回（压过 PPE.Update 的 AutoFocus 与 Settings()）；PPE 面板 / F1 显示仍是 cfg 值。无 UI / 配置项；依赖已装 PPE 与 Timeline |
| Timeline.dll.bak-20261224 | 原版 Timeline 备份（2026-12-24 改动前的原始文件） |
| Timeline.dll.重叠跳过 / Timeline.dllbk / Timeline.dllbk1 | 更早的备份文件，非生效文件，可择机清理 |
| BoxSelect.KKS.dll.disabled | 已禁用。它是 Studio 主视口 Alt+左键框选角色/道具骨骼的插件，与 Timeline 的 Alt 划选/加关键帧全局冲突，会导致已有选中被取消，故重命名禁用 |
| 重复安装项 | `ConfigurationManager.dll` 在根目录与 `ConfigurationManager/`、`KKS_BepisPlugins/` 三处都有，加载时只用其一，不影响功能 |
| 未列出的纯依赖 | `LitJSON`、`mcs.dll`、`StirlingLabs.Assimp.Net`、`ICSharpCode.SharpZipLib`、`Valve.Newtonsoft.Json`、`ExIni`、各 `XUnity.*.Core` 等，均为上面插件的运行库 |

## 十四、按用途快速索引

- 出资产 / 做镜头：Timeline、MoarCamz、OrthographicCamera、PerspectiveX、LightManager、LightSettings、LightShafts、KKS_PostProcessingEffect、KKS_TwoLut、CameraFrameMask、VideoExport、TheBirdOfHermes
- 摆姿势 / 打动作：KKSPE、KKS_AdvIKPlugin、KKS_FKIK、KKS_FKHeightAdjustUI、NodesConstraints、PoseLib、AutoKeyframe、AnimationLoader
- 捏人 / 改体型：KKSABMX、MoreAccessories、KKS_MakerSearch、DynamicBone 系列、KKS_Bulge、KKS_Pushup、KKS_SkinEffects
- 材质 / 换 shader：MaterialEditor、MassShaderEditor、MaterialEditorClipboard、ShaderSwapper、ShaderFixer、KKPRimController
- 汉化 / 排错：XUnity.AutoTranslator、TextResourceRedirector、ConfigurationManager、RuntimeUnityEditor、BepInEx.MessageCenter、IllusionFixes 全套

> AI生成
