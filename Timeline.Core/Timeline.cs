using Studio;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using BepInEx.Logging;
using KKAPI.Studio.UI.Toolbars;
using ToolBox;
using ToolBox.Extensions;
using UILib;
using UILib.ContextMenu;
using UILib.EventHandlers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Button = UnityEngine.UI.Button;
using Type = System.Type;
#if IPA
using Harmony;
using IllusionPlugin;
#elif BEPINEX
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
#endif
#if KOIKATSU || SUNSHINE
using Expression = ExpressionBone;
using ExtensibleSaveFormat;
using Sideloader.AutoResolver;
using KKAPI.Studio.UI;
#elif AISHOUJO || HONEYSELECT2
using CharaUtils;
using ExtensibleSaveFormat;
#endif

namespace Timeline
{
#if BEPINEX
    [BepInPlugin(GUID, Name, Version)]
#if KOIKATSU || SUNSHINE
    [BepInProcess("CharaStudio")]
    [BepInDependency(Sideloader.Sideloader.GUID, Sideloader.Sideloader.Version)]
#elif AISHOUJO || HONEYSELECT2
    [BepInProcess("StudioNEOV2")]
#endif
    [BepInDependency(KKAPI.KoikatuAPI.GUID, KKAPI.KoikatuAPI.VersionConst)]
#endif
    public partial class Timeline : GenericPlugin
#if IPA
                            , IEnhancedPlugin
#endif
    {
        #region Constants
        public const string Name = "Timeline";
        public const string Version = "1.5.6";
        public const string GUID = "com.joan6694.illusionplugins.timeline";
        internal const string _ownerId = "Timeline";
        public const string LoopFromId = "loop_from";
        public const string LoopToId = "loop_to";
        public const string LoopStatId = "loop_stat";
        public const string LoopEndId = "loop_end";
#if KOIKATSU || AISHOUJO || HONEYSELECT2
        private const int _saveVersion = 0;
        private const string _extSaveKey = "timeline";
#endif
        #endregion

#if IPA
        public override string Name { get { return _name; } }
        public override string Version { get { return _version; } }
        public override string[] Filter { get { return new[] { "StudioNEO_32", "StudioNEO_64" }; } }
#endif

        #region Private Types
        private class HeaderDisplay
        {
            public GameObject gameObject;
            public LayoutElement layoutElement;
            public RectTransform container;
            public Text name;
            public InputField inputField;

            public bool expanded = true;
            public GroupNode<InterpolableGroup> group;
        }

        private class InterpolableDisplay
        {
            public GameObject gameObject;
            public LayoutElement layoutElement;
            public RectTransform container;
            public CanvasGroup group;
            public Toggle enabled;
            public Text name;
            public InputField inputField;
            public Image background;
            public Image selectedOutline;
            public RawImage gridBackground;

            public LeafNode<Interpolable> interpolable;
        }

        private class InterpolableModelDisplay
        {
            public GameObject gameObject;
            public LayoutElement layoutElement;
            public Text name;

            public InterpolableModel model;
        }

        private class KeyframeDisplay
        {
            public GameObject gameObject;
            public RawImage image;

            public Keyframe keyframe;
        }

        private class CurveKeyframeDisplay
        {
            public GameObject gameObject;
            public RawImage image;
            public PointerDownHandler pointerDownHandler;
            public ScrollHandler scrollHandler;
            public DragHandler dragHandler;
            public PointerEnterHandler pointerEnterHandler;
        }

        private class SingleFileDisplay
        {
            public Toggle toggle;
            public Text text;
        }

        private class InterpolableGroup
        {
            public string name;
            public bool expanded = true;
        }

        #endregion

        #region Private Variables

        internal static new ManualLogSource Logger;
        internal static Timeline _self;
        private static string _assemblyLocation;
        private static string _singleFilesFolder;
        private static bool _refreshInterpolablesListScheduled = false;
        private bool _loaded = false;
        private static TimelineButton _toolbarButton;

        private int _totalActiveExpressions = 0;
        private int _currentExpressionIndex = 0;
        private readonly HashSet<Expression> _allExpressions = new HashSet<Expression>();
        internal List<InterpolableModel> _interpolableModelsList = new List<InterpolableModel>();
        internal Dictionary<string, List<InterpolableModel>> _interpolableModelsDictionary = new Dictionary<string, List<InterpolableModel>>();
        private readonly Dictionary<string, int> _hardCodedOwnerOrder = new Dictionary<string, int>()
        {
            {_ownerId, 0},
            {"HSPE", 1},
            {"KKPE", 1},
            {"RendererEditor", 2},
            {"NodesConstraints", 3}
        };
        internal Dictionary<Transform, GuideObject> _allGuideObjects;
        internal HashSet<GuideObject> _selectedGuideObjects;
        private readonly List<Interpolable> _toDelete = new List<Interpolable>();
        private readonly Dictionary<int, Interpolable> _interpolables = new Dictionary<int, Interpolable>();
        private readonly Tree<Interpolable, InterpolableGroup> _interpolablesTree = new Tree<Interpolable, InterpolableGroup>();

        private const float _baseGridWidth = 300f;
        private const int _interpolableMaxHeight = 32;
        private const int _interpolableMinHeight = 15;
        private int interpolableHeight = _interpolableMaxHeight;
        private const float _curveGridCellSizePercent = 1f / 24f;
        private Canvas _ui;
        private Sprite _linkSprite;
        private Sprite _colorSprite;
        private Sprite _renameSprite;
        private Sprite _newFolderSprite;
        private Sprite _addSprite;
        private Sprite _addToFolderSprite;
        private Sprite _chevronUpSprite;
        private Sprite _chevronDownSprite;
        private Sprite _deleteSprite;
        private Sprite _checkboxSprite;
        private Sprite _checkboxCompositeSprite;
        private Sprite _selectAllSprite;

        private RectTransform _timelineWindow;
        private GameObject _toastRoot;
        private Text _toastText;
        private float _toastHideAt;
#if IPA
        private static HarmonyInstance _harmony;
#elif BEPINEX
        private static Harmony _harmony;
#endif
        private GameObject _helpPanel;
        private RectTransform _cursor;
        private RectTransform _grid;
        private RawImage _gridImage;
        private RectTransform _gridTop;
        private bool _isDraggingCursor;
        private ScrollRect _verticalScrollView;
        private ScrollRect _horizontalScrollView;
        private Toggle _allToggle;
        private InputField _interpolablesSearchField;
        private Regex _interpolablesSearchRegex;
        private InputField _frameRateInputField;
        private InputField _timeInputField;
        private InputField _durationInputField;
        private InputField _blockLengthInputField;
        private InputField _divisionsInputField;
        private InputField _speedInputField;
        private GameObject _singleFilePrefab;
        private GameObject _singleFilesPanel;
        private RectTransform _singleFilesContainer;
        private InputField _singleFileNameField;
        private readonly List<SingleFileDisplay> _displayedSingleFiles = new List<SingleFileDisplay>();
        private float _zoomLevel = 1f;
        private RectTransform _textsContainer;
        private readonly List<Text> _timeTexts = new List<Text>();
        private readonly List<Image> _timeTicks = new List<Image>();
        private readonly List<Image> _gridTicks = new List<Image>();
        private RectTransform _resizeHandle;
        private GameObject _keyframeWindow;
        private Text _keyframeInterpolableNameText;
        private Button _keyframeSelectPrevButton;
        private Button _keyframeSelectNextButton;
        private InputField _keyframeTimeTextField;
        private Button _keyframeUseCurrentTimeButton;
        private Text _keyframeValueText;
        private Button _keyframeUseCurrentValueButton;
        private RectTransform _keyframeTagSelectRoot;
        private Text _keyframeDeleteButtonText;
        private GameObject _headerPrefab;
        private readonly List<HeaderDisplay> _displayedOwnerHeader = new List<HeaderDisplay>();
        private GameObject _interpolablePrefab;
        private GameObject _interpolableModelPrefab;
        private readonly List<InterpolableDisplay> _displayedInterpolables = new List<InterpolableDisplay>();
        private readonly List<InterpolableModelDisplay> _displayedInterpolableModels = new List<InterpolableModelDisplay>();
        private readonly List<float> _gridHeights = new List<float>();
        private readonly List<RawImage> _interpolableSeparators = new List<RawImage>();
        private readonly List<RawImage> _loopRegionOverlays = new List<RawImage>();
        private readonly Dictionary<string, float> _tagLoopScales = new Dictionary<string, float>();
        private float _lastConflictLogTime = -999f;
        private Dictionary<string, TagLoopRegion> _cachedTagLoopRegions;
        private int _tagLoopRegionsCacheFrame = -1;
        private Interpolable _cachedTimeScaleTrack;
        private int _timeScaleTrackCacheFrame = -1;
        private bool _timeScaleTrackIsSimple = true; // no track or effectively constant
        private RectTransform _keyframesContainer;
        private RectTransform _miscContainer;
        private GameObject _keyframePrefab;
        private readonly List<KeyframeDisplay> _displayedKeyframes = new List<KeyframeDisplay>();
        private Material _keyframesBackgroundMaterial;
        private Text _tooltip;
        private GameObject _curveKeyframePrefab;
        private RawImage _curveContainer;
        private readonly Texture2D _curveTexture = new Texture2D(512, 1, TextureFormat.RFloat, false, true);
        private InputField _curveTimeInputField;
        private Slider _curveTimeSlider;
        private InputField _curveValueInputField;
        private Slider _curveValueSlider;
        private InputField _curveInTangentInputField;
        private Slider _curveInTangentSlider;
        private InputField _curveOutTangentInputField;
        private Slider _curveOutTangentSlider;
        private RectTransform _cursor2;
        private readonly List<CurveKeyframeDisplay> _displayedCurveKeyframes = new List<CurveKeyframeDisplay>();
        private readonly AnimationCurve _linePreset = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        private readonly AnimationCurve _topPreset = new AnimationCurve(new UnityEngine.Keyframe(0f, 0f, 2f, 2f), new UnityEngine.Keyframe(1f, 1f, 0f, 0f));
        private readonly AnimationCurve _bottomPreset = new AnimationCurve(new UnityEngine.Keyframe(0f, 0f, 0f, 0f), new UnityEngine.Keyframe(1f, 1f, 2f, 2f));
        private readonly AnimationCurve _hermitePreset = new AnimationCurve(new UnityEngine.Keyframe(0f, 0f, 0f, 0f), new UnityEngine.Keyframe(1f, 1f, 0f, 0f));
        private readonly AnimationCurve _stairsPreset = new AnimationCurve(new UnityEngine.Keyframe(0f, 0f, 0f, 0f), new UnityEngine.Keyframe(1f, 1f, float.PositiveInfinity, 0f));

        private bool _isPlaying;
        private float _startTime;
        private float _playbackTime;
        private float _duration = 10f;
        private float _blockLength = 10f;
        private int _divisions = 10;
        private int _desiredFrameRate = 60;
        private readonly List<Interpolable> _selectedInterpolables = new List<Interpolable>();
        private readonly List<KeyValuePair<float, Keyframe>> _selectedKeyframes = new List<KeyValuePair<float, Keyframe>>();
        private readonly List<KeyValuePair<float, Keyframe>> _copiedKeyframes = new List<KeyValuePair<float, Keyframe>>();
        private readonly List<KeyValuePair<float, Keyframe>> _cutKeyframes = new List<KeyValuePair<float, Keyframe>>();
        private readonly Dictionary<KeyframeDisplay, float> _selectedKeyframesXOffset = new Dictionary<KeyframeDisplay, float>();
        private double _keyframeSelectionSize;
        private int _selectedKeyframeCurvePointIndex = -1;
        private ObjectCtrlInfo _selectedOCI;
        private GuideObject _selectedGuideObject;
        private readonly AnimationCurve _copiedKeyframeCurve = new AnimationCurve();

        private bool _isAreaSelecting;
        private Vector2 _areaSelectFirstPoint;
        private RectTransform _selectionArea;

        #endregion

        #region Accessors
        public static float playbackTime { get { return _self._playbackTime; } }
        public static float duration { get { return _self._duration; } }
        public static bool isPlaying
        {
            get { return _self._isPlaying; }
            set
            {
                if (_self._isPlaying != value)
                {
                    _self._isPlaying = value;
                    _toolbarButton?.UpdateButton();
                }
            }
        }
        #endregion

        internal static ConfigEntry<KeyboardShortcut> ConfigMainWindowShortcut { get; private set; }
        internal static ConfigEntry<KeyboardShortcut> ConfigPlayPauseShortcut { get; private set; }
        internal static ConfigEntry<KeyboardShortcut> ConfigKeyframeCopyShortcut { get; private set; }
        internal static ConfigEntry<KeyboardShortcut> ConfigKeyframeCutShortcut { get; private set; }
        internal static ConfigEntry<KeyboardShortcut> ConfigKeyframePasteShortcut { get; private set; }
        internal static ConfigEntry<Autoplay> ConfigAutoplay { get; private set; }
        internal static ConfigEntry<float> ConfigLoopGroupWindowX { get; private set; }
        internal static ConfigEntry<float> ConfigLoopGroupWindowY { get; private set; }
        internal static ConfigEntry<float> ConfigWindowX { get; private set; }
        internal static ConfigEntry<float> ConfigWindowY { get; private set; }
        internal static ConfigEntry<float> ConfigWindowWidth { get; private set; }
        internal static ConfigEntry<float> ConfigWindowHeight { get; private set; }

        internal enum Autoplay
        {
            Ignore,
            Yes,
            No
        }


        #region Unity Methods
        protected override void Awake()
        {
            base.Awake();

            ConfigMainWindowShortcut = Config.Bind("Config", "Open Timeline UI", new KeyboardShortcut(KeyCode.T, KeyCode.LeftControl));
            ConfigPlayPauseShortcut = Config.Bind("Config", "Play or Pause Timeline", new KeyboardShortcut(KeyCode.T, KeyCode.LeftShift));
            ConfigKeyframeCopyShortcut = Config.Bind("Config", "Copy Keyframes", new KeyboardShortcut(KeyCode.C, KeyCode.LeftControl));
            ConfigKeyframeCutShortcut = Config.Bind("Config", "Cut Keyframes", new KeyboardShortcut(KeyCode.X, KeyCode.LeftControl));
            ConfigKeyframePasteShortcut = Config.Bind("Config", "PasteKeyframes", new KeyboardShortcut(KeyCode.V, KeyCode.LeftControl));
            ConfigAutoplay = Config.Bind("Config", "Autoplay", Autoplay.Ignore);
            ConfigLoopGroupWindowX = Config.Bind("Loop Group Editor", "Window X", -999f, "Remembered editor window X");
            ConfigLoopGroupWindowY = Config.Bind("Loop Group Editor", "Window Y", -999f, "Remembered editor window Y");
            ConfigWindowX = Config.Bind("Window Position", "Window X", WindowPosUnset, "Remembered timeline main window X (canvas coordinates, auto-written on exit)");
            ConfigWindowY = Config.Bind("Window Position", "Window Y", WindowPosUnset, "Remembered timeline main window Y (canvas coordinates, auto-written on exit)");
            ConfigWindowWidth = Config.Bind("Window Position", "Window Width", WindowSizeUnset, "Remembered timeline main window width (auto-written on exit)");
            ConfigWindowHeight = Config.Bind("Window Position", "Window Height", WindowSizeUnset, "Remembered timeline main window height (auto-written on exit)");

            // 退出时把主窗口位置写进配置，下次启动等窗口大小稳定后恢复
            Application.quitting += SaveWindowPos;

            _self = this;
            Logger = base.Logger;

            _assemblyLocation = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            _singleFilesFolder = Path.Combine(_assemblyLocation, Path.Combine(Name, "Single Files"));

#if HONEYSELECT
            HSExtSave.HSExtSave.RegisterHandler("timeline", null, null, this.SceneLoad, this.SceneImport, this.SceneWrite, null, null);
#else
            ExtensibleSaveFormat.ExtendedSave.SceneBeingLoaded += OnSceneLoad;
            ExtensibleSaveFormat.ExtendedSave.SceneBeingImported += OnSceneImport;
            ExtensibleSaveFormat.ExtendedSave.SceneBeingSaved += OnSceneSave;
#endif
            var harmonyInstance = HarmonyExtensions.CreateInstance(GUID);
            _harmony = harmonyInstance;
            harmonyInstance.PatchAll(Assembly.GetExecutingAssembly());
            OCI_OnDelete_Patches.ManualPatch(harmonyInstance);
            MaterialEditorTimelineFix.TryPatch(harmonyInstance);
        }

#if HONEYSELECT
        protected override void LevelLoaded(int level)
        {
            if (level == 3)
                this.Init();
        }
#elif SUNSHINE || HONEYSELECT2 || AISHOUJO
        protected override void LevelLoaded(Scene scene, LoadSceneMode mode)
        {
            base.LevelLoaded(scene, mode);
            if (mode == LoadSceneMode.Single && scene.buildIndex == 2)
                Init();
        }

#elif KOIKATSU
        protected override void LevelLoaded(Scene scene, LoadSceneMode mode)
        {
            base.LevelLoaded(scene, mode);
            if (mode == LoadSceneMode.Single && scene.buildIndex == 1)
                Init();
        }
#endif

        protected override void Update()
        {
            if (_loaded == false)
                return;

            if (ConfigMainWindowShortcut.Value.IsDown())
            {
                ToggleUiVisible();
            }
            if (ConfigPlayPauseShortcut.Value.IsDown())
            {
                if (_isPlaying)
                    Pause();
                else
                    Play();
            }

            _totalActiveExpressions = _allExpressions.Count(e => e.enabled && e.gameObject.activeInHierarchy);
            _currentExpressionIndex = 0;

            if (_toastHideAt > 0f && Time.unscaledTime >= _toastHideAt)
            {
                _toastHideAt = 0f;
                if (_toastRoot != null)
                    _toastRoot.SetActive(false);
            }

            //This bullshit is obligatory because when a node is selected on an object that is not selected in the workspace, the selected object doesn't get switched.
            GuideObject guideObject = _selectedGuideObjects.FirstOrDefault();
            if (_selectedGuideObject != guideObject)
            {
                ObjectCtrlInfo objectCtrlInfo = null;
                _selectedGuideObject = guideObject;
                while (guideObject != null)
                {
                    ObjectCtrlInfo newOCI = Studio.Studio.Instance.dicObjectCtrl.FirstOrDefault(p => p.Value.guideObject == guideObject).Value;
                    if (newOCI != null)
                    {
                        objectCtrlInfo = newOCI;
                        break;
                    }
                    guideObject = guideObject.parentGuide;
                }

                if (_selectedOCI != objectCtrlInfo)
                {
                    _selectedOCI = objectCtrlInfo;
                    UpdateInterpolablesView();
                    UpdateKeyframeWindow(false);
                }
            }

            if (_toDelete.Count != 0)
            {
                try
                {
                    RemoveInterpolables(_toDelete);
                }
                catch (Exception ex)
                {
                    Logger.LogError("Failed to Remove Interpolables from toDelete list: " + ex);
                }
                _toDelete.Clear();
            }
            if (_tooltip.transform.parent.gameObject.activeSelf)
            {
                Vector2 localPoint;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)_tooltip.transform.parent.parent, Input.mousePosition, _ui.worldCamera, out localPoint))
                    _tooltip.transform.parent.position = _tooltip.transform.parent.parent.TransformPoint(localPoint);
            }

            if (_ui.gameObject.activeSelf)
            {
                if (ConfigKeyframeCopyShortcut.Value.IsDown())
                    CopyKeyframes();
                else if (ConfigKeyframeCutShortcut.Value.IsDown())
                    CutKeyframes();
                else if (ConfigKeyframePasteShortcut.Value.IsDown())
                    PasteKeyframes();

                // E: 开关帧详情面板 (选中关键帧后按 E 切换显示)
                if (Input.GetKeyDown(KeyCode.E) && Input.GetKey(KeyCode.LeftControl) == false && Input.GetKey(KeyCode.LeftAlt) == false && Input.GetKey(KeyCode.LeftShift) == false)
                {
                    GameObject hotkeySel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                    bool hotkeyTyping = hotkeySel != null && hotkeySel.GetComponentInParent<InputField>() != null;
                    if (hotkeyTyping == false)
                        ToggleKeyframeWindowHotkey();
                }

                // Ctrl+Z 撤销 / Ctrl+Shift+Z、Ctrl+Y 重做 / T 加关键帧 / F2 重命名（原 ShalltyUtils 快捷键）
                {
                    GameObject hotSel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                    bool typing = hotSel != null && hotSel.GetComponentInParent<InputField>() != null;
                    if (typing == false)
                    {
                        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                        bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                        if (ctrl && shift == false && alt == false && Input.GetKeyDown(KeyCode.Z))
                            KfUndo();
                        else if (ctrl && shift && alt == false && Input.GetKeyDown(KeyCode.Z))
                            KfRedo();
                        else if (ctrl && shift == false && alt == false && Input.GetKeyDown(KeyCode.Y))
                            KfRedo();
                        else if (ctrl == false && shift == false && alt == false && Input.GetKeyDown(KeyCode.T))
                            KfHotkeyAddKeyframe();
                        else if (ctrl == false && shift == false && alt == false && Input.GetKeyDown(KeyCode.F2))
                            KfHotkeyRename();
                    }
                }

                if (_speedInputField.isFocused == false)
                    _speedInputField.text = Time.timeScale.ToString("0.#####");
            }

            InterpolateBefore();
        }

        private void ToggleUiVisible()
        {
            _ui.gameObject.SetActive(!_ui.gameObject.activeSelf);
            if (_ui.gameObject.activeSelf)
                this.ExecuteDelayed2(() =>
                {
                    UpdateInterpolablesView();
                    this.ExecuteDelayed2(
                        () => // I know that's weird but it prevents the grid sometimes disappearing, fuck unity 5.3 I guess
                        {
                            _grid.parent.gameObject.SetActive(false);
                            _grid.parent.gameObject.SetActive(true);
                            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)_grid.parent);
                        }, 4);
                }, 2);
            else
            {
                UIUtility.HideContextMenu();
                _toolbarButton?.UpdateButton();
            }
        }

        private void PostLateUpdate()
        {
            if (_ui.gameObject.activeSelf && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(2)) && UIUtility.IsContextMenuDisplayed() && UIUtility.WasClickInContextMenu() == false)
            {
                UIUtility.HideContextMenu();
                _toolbarButton?.UpdateButton();
            }

            InterpolateAfter();
        }

        #region Window Position Memory

        private const float WindowPosUnset = -99999f;
        private const float WindowSizeUnset = -1f;

        /// <summary>退出前记录时间轴主窗口位置与尺寸；下次启动在窗口大小稳定后恢复。</summary>
        private void SaveWindowPos()
        {
            if (_timelineWindow == null)
                return;
            try
            {
                ConfigWindowX.Value = _timelineWindow.anchoredPosition.x;
                ConfigWindowY.Value = _timelineWindow.anchoredPosition.y;
                ConfigWindowWidth.Value = _timelineWindow.sizeDelta.x;
                ConfigWindowHeight.Value = _timelineWindow.sizeDelta.y;
                Config.Save();
            }
            catch (Exception e)
            {
                Logger.LogError("Failed to save window position: " + e.Message);
            }
        }

        /// <summary>
        /// 等 Screen 尺寸连续 20 帧不变后再恢复窗口位置。
        /// KKS_StartupWindowSize 会在进入工作室几帧后才应用配置的分辨率并可能移动窗口，
        /// 恢复得太早会被分辨率变化顶掉，夹取范围也会用错屏幕尺寸；超时 15 秒则兜底直接恢复。
        /// </summary>
        private IEnumerator RestoreWindowPosWhenReady()
        {
            int lastW = -1;
            int lastH = -1;
            int stableFrames = 0;
            float deadline = Time.realtimeSinceStartup + 15f;
            while (stableFrames < 20 && Time.realtimeSinceStartup < deadline)
            {
                if (Screen.width == lastW && Screen.height == lastH)
                    stableFrames++;
                else
                {
                    stableFrames = 0;
                    lastW = Screen.width;
                    lastH = Screen.height;
                }
                yield return null;
            }

            if (_timelineWindow == null || ConfigWindowX.Value < -90000f || ConfigWindowY.Value < -90000f)
                yield break;

            // 尺寸：与 Resize Handle（OnResizeWindow）同一套夹取范围
            if (ConfigWindowWidth.Value > 300f && ConfigWindowHeight.Value > 150f)
            {
                Vector2 canvasSize = ((RectTransform)_ui.transform).rect.size;
                float w = Mathf.Clamp(ConfigWindowWidth.Value, 615f, canvasSize.x * 0.85f);
                float h = Mathf.Clamp(ConfigWindowHeight.Value, 330f, canvasSize.y * 0.85f);
                _timelineWindow.sizeDelta = new Vector2(w, h);
            }

            _timelineWindow.anchoredPosition = new Vector2(ConfigWindowX.Value, ConfigWindowY.Value);
            ClampWindowInsideCanvas(_timelineWindow, (RectTransform)_ui.transform);
        }

        /// <summary>与拖动时的 MovableWindow.Limit 同一套夹取：窗口整体保持在画布内。</summary>
        private static void ClampWindowInsideCanvas(RectTransform window, RectTransform canvas)
        {
            if (window == null || canvas == null || !window.gameObject.activeInHierarchy)
                return;
            Vector3[] w = new Vector3[4];
            Vector3[] c = new Vector3[4];
            window.GetWorldCorners(w);
            canvas.GetWorldCorners(c);
            Vector3 shift = Vector3.zero;
            if (w[0].x < c[0].x) shift.x = c[0].x - w[0].x;
            if (w[2].x > c[2].x) shift.x = c[2].x - w[2].x;
            if (w[0].y < c[0].y) shift.y = c[0].y - w[0].y;
            if (w[2].y > c[2].y) shift.y = c[2].y - w[2].y;
            if (shift != Vector3.zero)
                window.position += shift;
        }

        #endregion
        #endregion

        #region Public Methods
        /// <summary>
        /// Start playback or pause it if it's already playing.
        /// </summary>
        public static void Play()
        {
            if (isPlaying == false)
            {
                isPlaying = true;
                _self._startTime = Time.time - _self._playbackTime;
            }
            else
                Pause();
        }

        /// <summary>
        /// Pause playback.
        /// </summary>
        public static void Pause()
        {
            isPlaying = false;
        }

        /// <summary>
        /// Stop playback and move cursor to the beginning.
        /// </summary>
        public static void Stop()
        {
            _self._playbackTime = 0f;
            _self.UpdateCursor();
            _self.Interpolate(true);
            _self.Interpolate(false);
            isPlaying = false;
        }
        
        /// <summary>
        /// Move playback cursor to the previous frame (based on desired framerate).
        /// </summary>
        public static void PreviousFrame()
        {
            float beat = 1f / _self._desiredFrameRate;
            float time = _self._playbackTime % _self._duration;
            float mod = time % beat;
            if (mod / beat < 0.5f)
                time -= mod;
            else
                time += beat - mod;
            time -= beat;
            if (time < 0f)
                time = 0f;
            _self.SeekPlaybackTime(time);
        }

        /// <summary>
        /// Move playback cursor to the next frame (based on desired framerate).
        /// </summary>
        public static void NextFrame()
        {
            float beat = 1f / _self._desiredFrameRate;
            float time = _self._playbackTime % _self._duration;
            float mod = time % beat;
            if (mod / beat < 0.5f)
                time -= mod;
            else
                time += beat - mod;
            time += beat;
            if (time > _self._duration)
                time = _self._duration;
            _self.SeekPlaybackTime(time);
        }

        /// <summary>
        /// Move playback cursor to the specified time (in seconds).
        /// </summary>
        public static void Seek(float t)
        {
            _self.SeekPlaybackTime(t);
        }


        /// <summary>
        /// Adds an InterpolableModel to the list.
        /// </summary>
        /// <param name="model"></param>
        public static void AddInterpolableModel(InterpolableModel model)
        {
            List<InterpolableModel> models;
            if (_self._interpolableModelsDictionary.TryGetValue(model.owner, out models) == false)
            {
                models = new List<InterpolableModel>();
                _self._interpolableModelsDictionary.Add(model.owner, models);
            }
            models.Add(model);
            _self._interpolableModelsList.Add(model);
        }

        /// <summary>
        /// Adds an InterpolableModel to the list with a constant parameter
        /// </summary>
        public static void AddInterpolableModelStatic(string owner,
                                                      string id,
                                                      object parameter,
                                                      string name,
                                                      InterpolableDelegate interpolateBefore,
                                                      InterpolableDelegate interpolateAfter,
                                                      Func<ObjectCtrlInfo, bool> isCompatibleWithTarget,
                                                      Func<ObjectCtrlInfo, object, object> getValue,
                                                      Func<object, XmlNode, object> readValueFromXml,
                                                      Action<object, XmlTextWriter, object> writeValueToXml,
                                                      Func<ObjectCtrlInfo, XmlNode, object> readParameterFromXml = null,
                                                      Action<ObjectCtrlInfo, XmlTextWriter, object> writeParameterToXml = null,
                                                      Func<ObjectCtrlInfo, object, object, object, bool> checkIntegrity = null,
                                                      bool useOciInHash = true,
                                                      Func<string, ObjectCtrlInfo, object, string> getFinalName = null,
                                                      Func<ObjectCtrlInfo, object, bool> shouldShow = null)
        {
            AddInterpolableModel(new InterpolableModel(owner, id, parameter, name, interpolateBefore, interpolateAfter, isCompatibleWithTarget, getValue, readValueFromXml, writeValueToXml, readParameterFromXml, writeParameterToXml, checkIntegrity, useOciInHash, getFinalName, shouldShow));
        }

        /// <summary>
        /// Adds an interpolableModel to the list with a dynamic parameter
        /// </summary>
        public static void AddInterpolableModelDynamic(string owner,
                                                       string id,
                                                       string name,
                                                       InterpolableDelegate interpolateBefore,
                                                       InterpolableDelegate interpolateAfter,
                                                       Func<ObjectCtrlInfo, bool> isCompatibleWithTarget,
                                                       Func<ObjectCtrlInfo, object, object> getValue,
                                                       Func<object, XmlNode, object> readValueFromXml,
                                                       Action<object, XmlTextWriter, object> writeValueToXml,
                                                       Func<ObjectCtrlInfo, object> getParameter,
                                                       Func<ObjectCtrlInfo, XmlNode, object> readParameterFromXml = null,
                                                       Action<ObjectCtrlInfo, XmlTextWriter, object> writeParameterToXml = null,
                                                       Func<ObjectCtrlInfo, object, object, object, bool> checkIntegrity = null,
                                                       bool useOciInHash = true,
                                                       Func<string, ObjectCtrlInfo, object, string> getFinalName = null,
                                                       Func<ObjectCtrlInfo, object, bool> shouldShow = null)
        {
            AddInterpolableModel(new InterpolableModel(owner, id, name, interpolateBefore, interpolateAfter, isCompatibleWithTarget, getValue, readValueFromXml, writeValueToXml, getParameter, readParameterFromXml, writeParameterToXml, checkIntegrity, useOciInHash, getFinalName, shouldShow));
        }

        /// <summary>
        /// Refreshes the list of displayed interpolables. This function is quite heavy as it must go through each InterpolableModel and check if it's compatible with the current target.
        /// It is called automatically by Timeline when selecting another Workspace object or GuideObject.
        /// </summary>
        public static void RefreshInterpolablesList()
        {
            if (_refreshInterpolablesListScheduled == false)
            {
                _refreshInterpolablesListScheduled = true;
                _self.ExecuteDelayed2(() =>
                {
                    _refreshInterpolablesListScheduled = false;
                    _self.UpdateInterpolablesView();
                });
            }
        }

        /// <summary>
        /// Get all keyframes that are currently selected.
        /// </summary>
        public static IEnumerable<KeyValuePair<float, Keyframe>> GetSelectedKeyframes()
        {
            return _self._selectedKeyframes;
        }

        /// <summary>
        /// Get all keyframes that are in the current project.
        /// </summary>
        /// <param name="onlyEnabled">Only get keyframes of enabled interpolables</param>
        public static IEnumerable<KeyValuePair<float, Keyframe>> GetAllKeyframes(bool onlyEnabled)
        {
            return GetAllInterpolables(onlyEnabled).SelectMany(x => x.keyframes);
        }

        /// <summary>
        /// Get all interpolables that are in the current project.
        /// </summary>
        /// <param name="onlyEnabled">Only get enabled interpolables</param>
        public static IEnumerable<Interpolable> GetAllInterpolables(bool onlyEnabled)
        {
            return onlyEnabled ? _self._interpolables.Values.Where(x => x.enabled) : _self._interpolables.Values;
        }

        /// <summary>
        /// Is the main timeline window visible?
        /// </summary>
        public static bool InterfaceVisible
        {
            get
            {
                return _self._ui.gameObject.activeSelf;
            }
            set
            {
                if (_self._ui.gameObject.activeSelf != value)
                    _self.ToggleUiVisible();
            }
        }

        /// <summary>
        /// Get an estimation of the real duration of the entire timeline, accounting for time scale changes.
        /// Calculation cost is not trivial (expect ~1ms execution cost for 50 seconds of timeline).
        /// </summary>
        public static float EstimateRealDuration()
        {
            float realDuration = 0;
            Interpolable interpolable = _self._interpolables.Values.FirstOrDefault(x => x.id == "timeScale");
            if (interpolable == null || !interpolable.enabled)
                return (Time.timeScale == 0) ? duration : duration / Time.timeScale;

            List<KeyValuePair<float, Keyframe>> keyframes = interpolable.keyframes.TakeWhile(x => x.Key <= duration).ToList();
            if (keyframes.Count == 0)
                return (Time.timeScale == 0) ? duration : duration / Time.timeScale;

            // In the interval [0, firstKeyframe], Timeline uses the value of the first keyframe
            realDuration += keyframes.First().Key / (float)keyframes.First().Value.value;

            KeyValuePair<float, Keyframe> keyframeAfterEnd = interpolable.keyframes.FirstOrDefault(x => x.Key > duration);
            if (!keyframeAfterEnd.Equals(default(KeyValuePair<float, Keyframe>)))
            {
                // In the interval [lastKeyframe, duration], Timeline still interpolates if there is a keyframe outside of the duration window
                KeyValuePair<float, Keyframe> lastKeyframe = keyframes.Last();
                float normalizedTime = (duration - lastKeyframe.Key) / (keyframeAfterEnd.Key - lastKeyframe.Key);
                float normalizedValue = keyframeAfterEnd.Value.curve.Evaluate(normalizedTime);
                float valueAtEnd = (float)lastKeyframe.Value.value + normalizedValue * ((float)keyframeAfterEnd.Value.value - (float)lastKeyframe.Value.value);
                realDuration += IntegrateTimescaleReciprocal(keyframeAfterEnd.Value.curve, (float)lastKeyframe.Value.value, valueAtEnd, duration - lastKeyframe.Key);
            }
            else
            {
                // In the interval [lastKeyframe, duration], Timeline uses the value of the last keyframe
                realDuration += (duration - keyframes.Last().Key) / (float)keyframes.Last().Value.value;
            }

            for (int i = 0; i < keyframes.Count - 1; i++)
            {
                KeyValuePair<float, Keyframe> current = keyframes.ElementAt(i);
                KeyValuePair<float, Keyframe> next = keyframes.ElementAt(i + 1);
                float value = IntegrateTimescaleReciprocal(current.Value.curve, (float)current.Value.value, (float)next.Value.value, next.Key - current.Key);
                realDuration += value;
            }
            return realDuration;
        }

        public static RectTransform MainWindowRectTransform => _self._timelineWindow;
        #endregion

        #region Private Methods
        private Interpolable AddInterpolable(InterpolableModel model)
        {
            bool added = false;
            Interpolable actualInterpolable = null;
            try
            {
                if (model.IsCompatibleWithTarget(_selectedOCI) == false)
                    return null;
                Interpolable interpolable = new Interpolable(_selectedOCI, model);
                if (_interpolables.TryGetValue(interpolable.GetHashCode(), out actualInterpolable) == false)
                {
                    _interpolables.Add(interpolable.GetHashCode(), interpolable);
                    _interpolablesTree.AddLeaf(interpolable);
                    actualInterpolable = interpolable;
                    added = true;
                }
                UpdateInterpolablesView();
                return actualInterpolable;
            }
            catch (Exception e)
            {
                Logger.LogError("Couldn't add interpolable with model:\n" + model + "\n" + e);
                if (added)
                {
                    _interpolables.Remove(actualInterpolable.GetHashCode());
                    _interpolablesTree.RemoveLeaf(actualInterpolable);
                    UpdateInterpolablesView();
                }
            }
            return null;
        }

        private void RemoveInterpolable(Interpolable interpolable)
        {
            _interpolables.Remove(interpolable.GetHashCode());
            int selectedIndex = _selectedInterpolables.IndexOf(interpolable);
            if (selectedIndex != -1)
                _selectedInterpolables.RemoveAt(selectedIndex);
            _interpolablesTree.RemoveLeaf(interpolable);
            _selectedKeyframes.RemoveAll(elem => elem.Value.parent == interpolable);
            UpdateInterpolablesView();
            UpdateKeyframeWindow(false);
        }

        private void RemoveInterpolables(IEnumerable<Interpolable> interpolables)
        {
            if (interpolables == _selectedInterpolables)
                interpolables = interpolables.ToArray();
            foreach (Interpolable interpolable in interpolables)
            {
                if (_interpolables.ContainsKey(interpolable.GetHashCode()))
                    _interpolables.Remove(interpolable.GetHashCode());
                _interpolablesTree.RemoveLeaf(interpolable);

                int index = _selectedInterpolables.IndexOf(interpolable);
                if (index != -1)
                    _selectedInterpolables.RemoveAt(index);
                _selectedKeyframes.RemoveAll(elem => elem.Value.parent == interpolable);
            }
            UpdateInterpolablesView();
            UpdateKeyframeWindow(false);
        }

        private void Init()
        {
            // Plugins loaded after this one (MaterialEditor lives in a subfolder) may not have been
            // available when Awake ran, so give the compatibility patch another chance here.
            MaterialEditorTimelineFix.TryPatch(_harmony);

            UIUtility.Init();

            BuiltInInterpolables.Populate();

            if (Camera.main.GetComponent<Expression>() == null)
                Camera.main.gameObject.AddComponent<Expression>();
            _allGuideObjects = (Dictionary<Transform, GuideObject>)GuideObjectManager.Instance.GetPrivate("dicGuideObject");
            _selectedGuideObjects = (HashSet<GuideObject>)GuideObjectManager.Instance.GetPrivate("hashSelectObject");
#if HONEYSELECT
            AssetBundle bundle = AssetBundle.LoadFromMemory(Assembly.GetExecutingAssembly().GetResource("Timeline.Resources.TimelineResources.unity3d"));
#elif KOIKATSU || AISHOUJO || HONEYSELECT2
            AssetBundle bundle = AssetBundle.LoadFromMemory(Assembly.GetExecutingAssembly().GetResource("Timeline.Resources.TimelineResourcesKoi.unity3d"));
#endif
            GameObject uiPrefab = bundle.LoadAsset<GameObject>("Canvas");
            _ui = GameObject.Instantiate(uiPrefab).GetComponent<Canvas>();
            CanvasGroup alphaGroup = _ui.GetComponent<CanvasGroup>();
            uiPrefab.hideFlags |= HideFlags.HideInHierarchy;
            _keyframePrefab = bundle.LoadAsset<GameObject>("Keyframe");
            _keyframePrefab.hideFlags |= HideFlags.HideInHierarchy;
            _keyframesBackgroundMaterial = bundle.LoadAsset<Material>("KeyframesBackground");
            _interpolablePrefab = bundle.LoadAsset<GameObject>("Interpolable");
            _interpolablePrefab.hideFlags |= HideFlags.HideInHierarchy;
            _interpolableModelPrefab = bundle.LoadAsset<GameObject>("InterpolableModel");
            _interpolableModelPrefab.hideFlags |= HideFlags.HideInHierarchy;
            _curveKeyframePrefab = bundle.LoadAsset<GameObject>("CurveKeyframe");
            _curveKeyframePrefab.hideFlags |= HideFlags.HideInHierarchy;
            _headerPrefab = bundle.LoadAsset<GameObject>("Header");
            _headerPrefab.hideFlags |= HideFlags.HideInHierarchy;
            _singleFilePrefab = bundle.LoadAsset<GameObject>("SingleFile");
            _singleFilePrefab.hideFlags |= HideFlags.HideInHierarchy;

            _ui.transform.Find("Timeline Window/Help Panel/Main Container/Scroll View/Viewport/Content/Text").GetComponent<Text>().text = System.Text.Encoding.Default.GetString(Assembly.GetExecutingAssembly().GetResource("Timeline.Resources.Help.txt"));

            foreach (Sprite sprite in bundle.LoadAllAssets<Sprite>())
            {
                switch (sprite.name)
                {
                    case "Link":
                        _linkSprite = sprite;
                        break;
                    case "Color":
                        _colorSprite = sprite;
                        break;
                    case "Rename":
                        _renameSprite = sprite;
                        break;
                    case "NewFolder":
                        _newFolderSprite = sprite;
                        break;
                    case "Add":
                        _addSprite = sprite;
                        break;
                    case "AddToFolder":
                        _addToFolderSprite = sprite;
                        break;
                    case "ChevronUp":
                        _chevronUpSprite = sprite;
                        break;
                    case "ChevronDown":
                        _chevronDownSprite = sprite;
                        break;
                    case "Delete":
                        _deleteSprite = sprite;
                        break;
                    case "Checkbox":
                        _checkboxSprite = sprite;
                        break;
                    case "CheckboxComposite":
                        _checkboxCompositeSprite = sprite;
                        break;
                    case "SelectAll":
                        _selectAllSprite = sprite;
                        break;
                }
            }

            bundle.Unload(false);

            _tooltip = _ui.transform.Find("Tooltip/Text").GetComponent<Text>();

            //Timeline window
            _timelineWindow = (RectTransform)_ui.transform.Find("Timeline Window");
            UIUtility.MakeObjectDraggable((RectTransform)_ui.transform.Find("Timeline Window/Top Container"), _timelineWindow, (RectTransform)_ui.transform);
            StartCoroutine(RestoreWindowPosWhenReady());
            _helpPanel = _ui.transform.Find("Timeline Window/Help Panel").gameObject;
            _singleFilesPanel = _ui.transform.Find("Timeline Window/Single Files Panel").gameObject;
            _singleFilesContainer = (RectTransform)_singleFilesPanel.transform.Find("Main Container/Scroll View/Viewport/Content");
            _singleFileNameField = _singleFilesPanel.transform.Find("Main Container/Buttons/Name").GetComponent<InputField>();
            _verticalScrollView = _ui.transform.Find("Timeline Window/Main Container/Timeline/Interpolables").GetComponent<ScrollRect>();
            _horizontalScrollView = _ui.transform.Find("Timeline Window/Main Container/Timeline/Scroll View").GetComponent<ScrollRect>();
            _allToggle = _ui.transform.Find("Timeline Window/Main Container/Timeline/Interpolables/Top/All").GetComponent<Toggle>();
            _interpolablesSearchField = _ui.transform.Find("Timeline Window/Main Container/Search").GetComponent<InputField>();
            _interpolablesSearchRegex = new Regex(".*", RegexOptions.IgnoreCase);
            _grid = (RectTransform)_ui.transform.Find("Timeline Window/Main Container/Timeline/Scroll View/Viewport/Content/Grid Container");
            _gridImage = _ui.transform.Find("Timeline Window/Main Container/Timeline/Scroll View/Viewport/Content/Grid Container/Grid/Viewport/Background").GetComponent<RawImage>();
            _gridImage.material = new Material(_gridImage.material);
            _gridTop = (RectTransform)_ui.transform.Find("Timeline Window/Main Container/Timeline/Scroll View/Viewport/Content/Grid Container/Texts/Background");
            _cursor = (RectTransform)_ui.transform.Find("Timeline Window/Main Container/Timeline/Scroll View/Viewport/Content/Grid Container/Cursor");
            _frameRateInputField = _ui.transform.Find("Timeline Window/Buttons/Play Buttons/FrameRate").GetComponent<InputField>();
            _timeInputField = _ui.transform.Find("Timeline Window/Buttons/Time").GetComponent<InputField>();
            _blockLengthInputField = _ui.transform.Find("Timeline Window/Buttons/Block Divisions/Block Length").GetComponent<InputField>();
            _divisionsInputField = _ui.transform.Find("Timeline Window/Buttons/Block Divisions/Divisions").GetComponent<InputField>();
            _durationInputField = _ui.transform.Find("Timeline Window/Buttons/Duration").GetComponent<InputField>();
            _speedInputField = _ui.transform.Find("Timeline Window/Buttons/Speed").GetComponent<InputField>();
            _textsContainer = (RectTransform)_ui.transform.Find("Timeline Window/Main Container/Timeline/Scroll View/Viewport/Content/Grid Container/Texts");
            _keyframesContainer = (RectTransform)_ui.transform.Find("Timeline Window/Main Container/Timeline/Scroll View/Viewport/Content/Grid Container/Grid/Viewport/Content");
            _selectionArea = (RectTransform)_ui.transform.Find("Timeline Window/Main Container/Timeline/Scroll View/Viewport/Content/Grid Container/Grid/Viewport/Content/Selection");
            _miscContainer = (RectTransform)_ui.transform.Find("Timeline Window/Main Container/Timeline/Scroll View/Viewport/Content/Grid Container/Grid/Viewport/Misc Content");
            _resizeHandle = (RectTransform)_ui.transform.Find("Timeline Window/Resize Handle");

#if SUNSHINE
            // The input text is not visible when typing in Sunshine. So change the color.
            var colors = _interpolablesSearchField.colors;
            colors.selectedColor = colors.normalColor * 0.75f;
            _interpolablesSearchField.colors = colors;
#endif

            _ui.transform.Find("Timeline Window/Buttons/Play Buttons/Play").GetComponent<Button>().onClick.AddListener(Play);
            _ui.transform.Find("Timeline Window/Buttons/Play Buttons/Pause").GetComponent<Button>().onClick.AddListener(Pause);
            _ui.transform.Find("Timeline Window/Buttons/Play Buttons/Stop").GetComponent<Button>().onClick.AddListener(Stop);
            _ui.transform.Find("Timeline Window/Buttons/Play Buttons/PrevFrame").GetComponent<Button>().onClick.AddListener(PreviousFrame);
            _ui.transform.Find("Timeline Window/Buttons/Play Buttons/NextFrame").GetComponent<Button>().onClick.AddListener(NextFrame);
            _ui.transform.Find("Timeline Window/Buttons/Single Files").GetComponent<Button>().onClick.AddListener(ToggleSingleFilesPanel);
            _singleFileNameField.onValueChanged.AddListener((s) => UpdateSingleFileSelection());
            _singleFilesPanel.transform.Find("Main Container/Buttons/Load").GetComponent<Button>().onClick.AddListener(LoadSingleFile);
            _singleFilesPanel.transform.Find("Main Container/Buttons/Save").GetComponent<Button>().onClick.AddListener(SaveSingleFile);
            _singleFilesPanel.transform.Find("Main Container/Buttons/Delete").GetComponent<Button>().onClick.AddListener(DeleteSingleFile);
            _ui.transform.Find("Timeline Window/Buttons/Help").GetComponent<Button>().onClick.AddListener(ToggleHelp);

            // Loop Group editor entry button: clone the Help button so size/colors match exactly
            {
                Transform buttonsRowTf = _ui.transform.Find("Timeline Window/Buttons");
                Button helpButton = _ui.transform.Find("Timeline Window/Buttons/Help").GetComponent<Button>();
                GameObject loopGo = Instantiate(helpButton.gameObject, buttonsRowTf);
                loopGo.name = "Loop Groups";
                RectTransform helpRt = (RectTransform)helpButton.transform;
                RectTransform loopRt = (RectTransform)loopGo.transform;
                loopRt.anchoredPosition = helpRt.anchoredPosition + new Vector2(helpRt.rect.width + 4f, 0f);
                loopGo.transform.SetSiblingIndex(helpButton.transform.GetSiblingIndex() + 1);
                Button loopButton = loopGo.GetComponent<Button>();
                loopButton.onClick = new Button.ButtonClickedEvent();
                loopButton.onClick.AddListener(ToggleLoopGroupEditor);
                Text loopLabel = loopGo.GetComponentInChildren<Text>(true);
                if (loopLabel != null)
                {
                    loopLabel.gameObject.name += "(XUAIGNORE)";
                    loopLabel.text = XuaSafe("循环组");
                }
                gameObject.AddComponent<LoopGroupEditorUpdater>();
            }

            _frameRateInputField.onEndEdit.AddListener(UpdateDesiredFrameRate);
            _timeInputField.onEndEdit.AddListener(UpdatePlaybackTime);
            _durationInputField.onEndEdit.AddListener(UpdateDuration);
            _blockLengthInputField.onEndEdit.AddListener(UpdateBlockLength);
            _blockLengthInputField.text = _blockLength.ToString();
            _divisionsInputField.onEndEdit.AddListener(UpdateDivisions);
            _divisionsInputField.text = _divisions.ToString();
            _speedInputField.onEndEdit.AddListener(UpdateSpeed);
            _keyframesContainer.gameObject.AddComponent<PointerDownHandler>().onPointerDown = OnKeyframeContainerMouseDown;
            _gridTop.gameObject.AddComponent<PointerDownHandler>().onPointerDown = OnGridTopMouse;
            _ui.transform.Find("Timeline Window/Top Container").gameObject.AddComponent<ScrollHandler>().onScroll = e =>
            {
                if (Input.GetKey(KeyCode.LeftControl))
                {
                    if (e.scrollDelta.y > 0)
                        alphaGroup.alpha = Mathf.Min(alphaGroup.alpha + 0.05f, 1f);
                    else
                        alphaGroup.alpha = Mathf.Max(alphaGroup.alpha - 0.05f, 0.1f);
                    e.Reset();
                }
                else
                {
                    if (e.scrollDelta.y > 0)
                      interpolableHeight = Mathf.Min(interpolableHeight + 1, _interpolableMaxHeight);
                    else
                      interpolableHeight = Mathf.Max(interpolableHeight - 1, _interpolableMinHeight);

                    UpdateInterpolablesView();
                }
              };
            DragHandler handler = _gridTop.gameObject.AddComponent<DragHandler>();
            //handler.onBeginDrag = (e) =>
            //{
            //    this.OnGridTopMouse(e);
            //    e.Reset();
            //};
            handler.onDrag = (e) =>
            {
                isPlaying = false;
                _isDraggingCursor = true;
                OnGridTopMouse(e);
                e.Reset();
            };
            handler.onEndDrag = (e) =>
            {
                _isDraggingCursor = false;
                OnGridTopMouse(e);
                e.Reset();
            };
            _gridTop.gameObject.AddComponent<ScrollHandler>().onScroll = e =>
            {
                if (e.scrollDelta.y > 0)
                    ZoomIn();
                else
                    ZoomOut();
                e.Reset();
            };
            _verticalScrollView.onValueChanged.AddListener(ScrollKeyframes);
            _keyframesContainer.gameObject.AddComponent<ScrollHandler>().onScroll = e =>
            {
                if (Input.GetKey(KeyCode.LeftControl))
                {
                    if (e.scrollDelta.y > 0)
                        ZoomIn();
                    else
                        ZoomOut();
                    e.Reset();
                }
                else if (Input.GetKey(KeyCode.LeftAlt))
                {
                    ScaleKeyframeSelection(e.scrollDelta.y);
                    e.Reset();
                }
                else if (Input.GetKey(KeyCode.LeftShift) == false)
                {
                    _verticalScrollView.OnScroll(e);
                    e.Reset();
                }
                else
                    _horizontalScrollView.OnScroll(e);
            };
            handler = _keyframesContainer.gameObject.AddComponent<DragHandler>();
            handler.onInitializePotentialDrag = (e) =>
            {
                PotentiallyBeginAreaSelect(e);
                e.Reset();
            };
            handler.onBeginDrag = (e) =>
            {
                BeginAreaSelect(e);
                e.Reset();
            };
            handler.onDrag = (e) =>
            {
                UpdateAreaSelect(e);
                e.Reset();
            };
            handler.onEndDrag = (e) =>
            {
                EndAreaSelect(e);
                e.Reset();
            };
            _allToggle.onValueChanged.AddListener(b => UpdateInterpolablesView());
            _interpolablesSearchField.onValueChanged.AddListener(InterpolablesSearch);
            handler = _resizeHandle.gameObject.AddComponent<DragHandler>();
            handler.onDrag = OnResizeWindow;

            //Keyframe window
            _keyframeWindow = _ui.transform.Find("Keyframe Window").gameObject;
            UIUtility.MakeObjectDraggable((RectTransform)_keyframeWindow.transform.Find("Top Container"), (RectTransform)_keyframeWindow.transform, (RectTransform)_ui.transform);
            _keyframeInterpolableNameText = _keyframeWindow.transform.Find("Main Container/Main Fields/Interpolable Name").GetComponent<Text>();
            _keyframeSelectPrevButton = _keyframeWindow.transform.Find("Main Container/Main Fields/Prev Next/Prev").GetComponent<Button>();
            _keyframeSelectNextButton = _keyframeWindow.transform.Find("Main Container/Main Fields/Prev Next/Next").GetComponent<Button>();
            _keyframeTimeTextField = _keyframeWindow.transform.Find("Main Container/Main Fields/Time/InputField").GetComponent<InputField>();
            _keyframeUseCurrentTimeButton = _keyframeWindow.transform.Find("Main Container/Main Fields/Use Current Time").GetComponent<Button>();
            _keyframeValueText = _keyframeWindow.transform.Find("Main Container/Main Fields/Value/Background/Text").GetComponent<Text>();
            if (_keyframeValueText.gameObject.name.Contains("XUAIGNORE") == false)
                _keyframeValueText.gameObject.name += "(XUAIGNORE)";
            _keyframeUseCurrentValueButton = _keyframeWindow.transform.Find("Main Container/Main Fields/Use Current").GetComponent<Button>();
            // Tag picker: 2-column grid under Value (avoids clipping by curve panel)
            {
                Transform mainFields = _keyframeWindow.transform.Find("Main Container/Main Fields");
                GameObject rootGo = new GameObject("TagSelect", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter), typeof(LayoutElement));
                rootGo.transform.SetParent(mainFields, false);
                _keyframeTagSelectRoot = rootGo.GetComponent<RectTransform>();

                Transform valueTf = mainFields.Find("Value");
                if (valueTf != null)
                    _keyframeTagSelectRoot.SetSiblingIndex(valueTf.GetSiblingIndex() + 1);
                else
                    _keyframeTagSelectRoot.SetAsLastSibling();

                GridLayoutGroup grid = rootGo.GetComponent<GridLayoutGroup>();
                grid.cellSize = new Vector2(88f, 24f);
                grid.spacing = new Vector2(4f, 4f);
                grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
                grid.startAxis = GridLayoutGroup.Axis.Horizontal;
                grid.childAlignment = TextAnchor.UpperLeft;
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = 2;
                grid.padding = new RectOffset(2, 2, 2, 2);

                ContentSizeFitter csf = rootGo.GetComponent<ContentSizeFitter>();
                csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                LayoutElement rootLe = rootGo.GetComponent<LayoutElement>();
                rootLe.minHeight = 28f;
                rootLe.preferredHeight = 28f;
                rootLe.flexibleWidth = 1f;

                _keyframeTagSelectRoot.anchorMin = new Vector2(0f, 1f);
                _keyframeTagSelectRoot.anchorMax = new Vector2(1f, 1f);
                _keyframeTagSelectRoot.pivot = new Vector2(0.5f, 1f);
                _keyframeTagSelectRoot.sizeDelta = new Vector2(0f, 28f);

                rootGo.SetActive(false);
            }

            Button deleteButton = _keyframeWindow.transform.Find("Main Container/Main Fields/Delete").GetComponent<Button>();
            _keyframeDeleteButtonText = deleteButton.GetComponentInChildren<Text>();

            _curveContainer = _keyframeWindow.transform.Find("Main Container/Curve Fields/Curve/Grid/Spline").GetComponent<RawImage>();
            _curveContainer.material = new Material(_curveContainer.material);
            _curveTimeInputField = _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Curve Point Time/InputField").GetComponent<InputField>();
            _curveTimeSlider = _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Curve Point Time/Slider").GetComponent<Slider>();
            _curveValueInputField = _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Curve Point Value/InputField").GetComponent<InputField>();
            _curveValueSlider = _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Curve Point Value/Slider").GetComponent<Slider>();
            _curveInTangentInputField = _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Curve Point InTangent/InputField").GetComponent<InputField>();
            _curveInTangentSlider = _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Curve Point InTangent/Slider").GetComponent<Slider>();
            _curveOutTangentInputField = _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Curve Point OutTangent/InputField").GetComponent<InputField>();
            _curveOutTangentSlider = _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Curve Point OutTangent/Slider").GetComponent<Slider>();
            _cursor2 = (RectTransform)_ui.transform.Find("Keyframe Window/Main Container/Curve Fields/Curve/Grid/Cursor");

            _keyframeWindow.transform.Find("Close").GetComponent<Button>().onClick.AddListener(CloseKeyframeWindow);
            _keyframeSelectPrevButton.onClick.AddListener(SelectPreviousKeyframe);
            _keyframeSelectNextButton.onClick.AddListener(SelectNextKeyframe);
            _keyframeUseCurrentTimeButton.onClick.AddListener(UseCurrentTime);
            _keyframeWindow.transform.Find("Main Container/Main Fields/Drag At Current Time").GetComponent<Button>().onClick.AddListener(DragAtCurrentTime);
            _keyframeUseCurrentValueButton.onClick.AddListener(UseCurrentValue);
            deleteButton.onClick.AddListener(DeleteSelectedKeyframes);

            // 内置「编辑关键帧值」两行控件（原 ShalltyUtils 功能）
            KfEditBuildUI(_keyframeWindow.transform.Find("Main Container/Main Fields"));


            _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Presets/Line").GetComponent<Button>().onClick.AddListener(() => ApplyKeyframeCurvePreset(_linePreset));
            _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Presets/Top").GetComponent<Button>().onClick.AddListener(() => ApplyKeyframeCurvePreset(_topPreset));
            _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Presets/Bottom").GetComponent<Button>().onClick.AddListener(() => ApplyKeyframeCurvePreset(_bottomPreset));
            _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Presets/Hermite").GetComponent<Button>().onClick.AddListener(() => ApplyKeyframeCurvePreset(_hermitePreset));
            _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Presets/Stairs").GetComponent<Button>().onClick.AddListener(() => ApplyKeyframeCurvePreset(_stairsPreset));

            _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Buttons/Copy").GetComponent<Button>().onClick.AddListener(CopyKeyframeCurve);
            _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Buttons/Paste").GetComponent<Button>().onClick.AddListener(PasteKeyframeCurve);
            _keyframeWindow.transform.Find("Main Container/Curve Fields/Fields/Buttons/Invert").GetComponent<Button>().onClick.AddListener(InvertKeyframeCurve);

            _keyframeTimeTextField.onEndEdit.AddListener(UpdateSelectedKeyframeTime);

            _curveContainer.gameObject.AddComponent<PointerDownHandler>().onPointerDown = OnCurveMouseDown;
            _curveTimeInputField.onEndEdit.AddListener(UpdateCurvePointTime);
            _curveTimeSlider.onValueChanged.AddListener(UpdateCurvePointTime);
            _curveValueInputField.onEndEdit.AddListener(UpdateCurvePointValue);
            _curveValueSlider.onValueChanged.AddListener(UpdateCurvePointValue);
            _curveInTangentInputField.onEndEdit.AddListener(UpdateCurvePointInTangent);
            _curveInTangentSlider.onValueChanged.AddListener(UpdateCurvePointInTangent);
            _curveOutTangentInputField.onEndEdit.AddListener(UpdateCurvePointOutTangent);
            _curveOutTangentSlider.onValueChanged.AddListener(UpdateCurvePointOutTangent);

            // 统一外观：把主窗口 / Keyframe 窗口换成 Loop 组那套配色（纯外观，不动功能）
            ThmApplyStaticTheme();

            _ui.gameObject.SetActive(false);
            _helpPanel.gameObject.SetActive(false);
            _singleFilesPanel.gameObject.SetActive(false);
            _keyframeWindow.gameObject.SetActive(false);
            _tooltip.transform.parent.gameObject.SetActive(false);

            UpdateInterpolablesView();

            _loaded = true;

            _toolbarButton = new TimelineButton(this);
            ToolbarManager.AddLeftToolbarControl(_toolbarButton);
        }

        private void ScrollKeyframes(Vector2 arg0)
        {
            _keyframesContainer.anchoredPosition = new Vector2(_keyframesContainer.anchoredPosition.x, _verticalScrollView.content.anchoredPosition.y);
            _miscContainer.anchoredPosition = new Vector2(_miscContainer.anchoredPosition.x, _verticalScrollView.content.anchoredPosition.y);
        }

        private void InterpolateBefore()
        {
            if (_isPlaying)
            {
                _playbackTime = (Time.time - _startTime) % _duration;
                UpdateCursor();
                Interpolate(true);
            }
        }

        private void InterpolateAfter()
        {
            if (_isPlaying)
                Interpolate(false);
        }

        private void Interpolate(bool before)
        {
            Dictionary<string, TagLoopRegion> regions = BuildTagLoopRegions();

            _interpolablesTree.Recurse((node, depth) =>
            {
                if (node.type != INodeType.Leaf)
                    return;
                Interpolable interpolable = ((LeafNode<Interpolable>)node).obj;
                if (interpolable.enabled == false)
                    return;
                if (before)
                {
                    if (interpolable.canInterpolateBefore == false)
                        return;
                }
                else
                {
                    if (interpolable.canInterpolateAfter == false)
                        return;
                }

                // Config marker tracks do not drive scene state
                if (interpolable.IsLoopConfigTrack())
                    return;

                float sampleTime;
                float loopFrom;
                float loopTo;
                bool inLoop = TryGetLoopSampleTime(interpolable, _playbackTime, regions, out sampleTime, out loopFrom, out loopTo);

                KeyValuePair<float, Keyframe> left = default;
                KeyValuePair<float, Keyframe> right = default;
                foreach (KeyValuePair<float, Keyframe> keyframePair in interpolable.keyframes)
                {
                    // When looping, ignore keyframes outside [from, to]
                    if (inLoop && (keyframePair.Key < loopFrom || keyframePair.Key > loopTo))
                        continue;

                    if (keyframePair.Key <= sampleTime)
                        left = keyframePair;
                    else
                    {
                        right = keyframePair;
                        break;
                    }
                }

                bool res = true;
                if (left.Value != null && right.Value != null)
                {
                    float normalizedTime = (sampleTime - left.Key) / (right.Key - left.Key);
                    normalizedTime = left.Value.curve.Evaluate(normalizedTime);
                    if (before)
                        res = interpolable.InterpolateBefore(left.Value.value, right.Value.value, normalizedTime);
                    else
                        res = interpolable.InterpolateAfter(left.Value.value, right.Value.value, normalizedTime);
                }
                else if (left.Value != null)
                {
                    if (before)
                        res = interpolable.InterpolateBefore(left.Value.value, left.Value.value, 0);
                    else
                        res = interpolable.InterpolateAfter(left.Value.value, left.Value.value, 0);
                }
                else if (right.Value != null)
                {
                    if (before)
                        res = interpolable.InterpolateBefore(right.Value.value, right.Value.value, 0);
                    else
                        res = interpolable.InterpolateAfter(right.Value.value, right.Value.value, 0);
                }
                if (res == false)
                    _toDelete.Add(interpolable);
            });
        }

        private sealed class TagLoopRegion
        {
            public float from;
            public float to;
            public readonly List<float> stats = new List<float>();
            public readonly List<float> ends = new List<float>();
            public bool valid;
            public string error;
            /// <summary>True when L≈1 across [from,to] → phase = progress % D.</summary>
            public bool scaleSimple = true;
            /// <summary>Cumulative G(phase)=∫_0^phase dθ/L(from+θ). Length = lutSize+1.</summary>
            public float[] gLut;
            public float gTotal; // G(D)
            public int lutSize;
        }

        private void LoopLog(string message)
        {
            Logger.LogMessage("[Loop] " + message);
        }

        private void LoopLogDebug(string message)
        {
            Logger.LogDebug("[Loop] " + message);
        }


        /// <summary>
        /// Union of all business-track tags (config tracks do not contribute).
        /// </summary>
        private List<string> CollectAllTrackTags()
        {
            var set = new HashSet<string>();
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                foreach (string t in interp.tags)
                {
                    string n = Interpolable.NormalizeTag(t);
                    if (n.Length > 0)
                        set.Add(n);
                }
            }
            var list = set.ToList();
            list.Sort();
            return list;
        }

        private Dictionary<string, TagLoopRegion> BuildTagLoopRegions()
        {
            // Rebuild at most once per frame (Interpolate can hit this many times)
            if (_cachedTagLoopRegions != null && _tagLoopRegionsCacheFrame == Time.frameCount)
                return _cachedTagLoopRegions;

            var regions = BuildTagLoopRegionsCore();
            _cachedTagLoopRegions = regions;
            _tagLoopRegionsCacheFrame = Time.frameCount;
            // Invalidate timescale track cache same frame scope
            _timeScaleTrackCacheFrame = -1;
            return regions;
        }

        private bool IsTagActiveAt(TagLoopRegion region, float globalTime, out float statTime)
        {
            statTime = 0f;
            if (region == null || region.valid == false)
                return false;

            float? foundStat = null;
            for (int s = region.stats.Count - 1; s >= 0; s--)
            {
                float st = region.stats[s];
                if (st > globalTime)
                    continue;
                if (st < region.from)
                    continue; // invalid
                foundStat = st;
                break;
            }
            if (foundStat.HasValue == false)
                return false;

            for (int e = 0; e < region.ends.Count; e++)
            {
                float et = region.ends[e];
                if (et > foundStat.Value && et <= globalTime)
                    return false;
            }

            statTime = foundStat.Value;
            return true;
        }

        /// <summary>
        /// Resolve sample time for a business track. Multi-tag conflict => global time + warning.
        /// </summary>
        private bool TryGetLoopSampleTime(Interpolable interp, float globalTime, Dictionary<string, TagLoopRegion> regions, out float sampleTime, out float loopFrom, out float loopTo)
        {
            sampleTime = globalTime;
            loopFrom = 0f;
            loopTo = 0f;

            if (interp.IsLoopConfigTrack())
                return false;
            if (interp.tags == null || interp.tags.Count == 0)
                return false;

            var active = new List<string>();
            var activeStat = new Dictionary<string, float>();
            foreach (string raw in interp.tags)
            {
                string tag = Interpolable.NormalizeTag(raw);
                if (tag.Length == 0)
                    continue;
                TagLoopRegion region;
                string key = tag;
                if (regions.ContainsKey(tag) == false)
                {
                    // Tracks may still carry the plain group name (typed by hand / legacy);
                    // resolve it to the group alias so the loop works before re-saving.
                    LoopGroupDefinition namedGroup = FindLoopGroupByTagKey(tag);
                    if (namedGroup == null)
                        continue;
                    key = GroupAlias(namedGroup);
                }
                if (regions.TryGetValue(key, out region) == false || region.valid == false)
                    continue;
                float st;
                if (IsTagActiveAt(region, globalTime, out st))
                {
                    active.Add(key);
                    activeStat[key] = st;
                }
            }

            if (active.Count == 0)
                return false;

            if (active.Count > 1)
            {
                if (Time.unscaledTime - _lastConflictLogTime > 1f)
                {
                    _lastConflictLogTime = Time.unscaledTime;
                    LoopLog("Conflict on \"" + (string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias) + "\": tags [" + string.Join(", ", active.ToArray()) + "] active at t=" + globalTime.ToString("0.###") + " — using global time.");
                }
                return false;
            }

            string chosen = active[0];
            TagLoopRegion reg = regions[chosen];
            float D = reg.to - reg.from;
            if (D <= 1e-8f)
            {
                sampleTime = reg.from;
                loopFrom = reg.from;
                loopTo = reg.to;
                return true;
            }

            // progress = ∫[stat→T] M(t) dt   (main timescale along axis)
            // phase from G(phase)=∫ dθ/L = progress % G(D)
            // ⇒ d(phase)/dT = M(T)*L(phase)  (product of main × loop-local timescale)
            float progress = GetMainProgressCached(activeStat[chosen], globalTime);
            if (progress < 0f)
                progress = 0f;

            float phase = MapProgressThroughLoopRegion(reg, D, progress);
            sampleTime = reg.from + phase;
            loopFrom = reg.from;
            loopTo = reg.to;
            return true;
        }

        // Per-frame cache: main progress from stat → current T
        private float _mainProgressCacheGlobalT = float.NaN;
        private readonly Dictionary<float, float> _mainProgressFromStat = new Dictionary<float, float>();

        private float GetMainProgressCached(float stat, float globalTime)
        {
            if (_mainProgressCacheGlobalT != globalTime)
            {
                _mainProgressFromStat.Clear();
                _mainProgressCacheGlobalT = globalTime;
            }
            float p;
            if (_mainProgressFromStat.TryGetValue(stat, out p))
                return p;
            p = IntegrateMainTimeScale(stat, globalTime);
            _mainProgressFromStat[stat] = p;
            return p;
        }

        private Interpolable GetTimeScaleTrackCached()
        {
            if (_timeScaleTrackCacheFrame == Time.frameCount)
                return _cachedTimeScaleTrack;
            _cachedTimeScaleTrack = null;
            _timeScaleTrackIsSimple = true;
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.enabled && interp.id == "timeScale")
                {
                    _cachedTimeScaleTrack = interp;
                    if (interp.keyframes.Count == 0)
                        _timeScaleTrackIsSimple = true;
                    else
                    {
                        _timeScaleTrackIsSimple = true;
                        foreach (KeyValuePair<float, Keyframe> kf in interp.keyframes)
                        {
                            float v = 1f;
                            try { v = System.Convert.ToSingle(kf.Value.value); } catch { v = 1f; }
                            if (Mathf.Abs(v - 1f) > 0.0001f)
                            {
                                _timeScaleTrackIsSimple = false;
                                break;
                            }
                        }
                    }
                    break;
                }
            }
            _timeScaleTrackCacheFrame = Time.frameCount;
            return _cachedTimeScaleTrack;
        }

        /// <summary>
        /// timeScale track at axis time t (with curve). No track → 1.
        /// </summary>
        private float EvaluateTimeScaleTrackAt(float globalTime)
        {
            Interpolable tsTrack = GetTimeScaleTrackCached();
            if (tsTrack == null || tsTrack.keyframes.Count == 0)
                return 1f;

            KeyValuePair<float, Keyframe> left = default(KeyValuePair<float, Keyframe>);
            KeyValuePair<float, Keyframe> right = default(KeyValuePair<float, Keyframe>);
            foreach (KeyValuePair<float, Keyframe> kf in tsTrack.keyframes)
            {
                if (kf.Key <= globalTime)
                    left = kf;
                else
                {
                    right = kf;
                    break;
                }
            }

            if (left.Value == null && right.Value == null)
                return 1f;
            if (left.Value == null)
                return Mathf.Max(1e-4f, System.Convert.ToSingle(right.Value.value));
            if (right.Value == null)
                return Mathf.Max(1e-4f, System.Convert.ToSingle(left.Value.value));

            float span = right.Key - left.Key;
            float nt = span <= 1e-12f ? 0f : (globalTime - left.Key) / span;
            nt = left.Value.curve.Evaluate(nt);
            float lv = System.Convert.ToSingle(left.Value.value);
            float rv = System.Convert.ToSingle(right.Value.value);
            return Mathf.Max(1e-4f, Mathf.LerpUnclamped(lv, rv, nt));
        }

        /// <summary>
        /// Main timescale M(t) on global axis (timeScale track, else Unity Time.timeScale / Speed).
        /// </summary>
        private float EvaluateMainTimeScaleAt(float globalTime)
        {
            Interpolable tsTrack = GetTimeScaleTrackCached();
            if (tsTrack != null && tsTrack.keyframes.Count > 0)
                return EvaluateTimeScaleTrackAt(globalTime);

            float s = Time.timeScale;
            if (_isPlaying == false && s <= 0f)
                return 1f;
            if (s <= 0f)
                return 0f;
            return s;
        }

        /// <summary>
        /// ∫_a^b M(t) dt. Fast path when M is constant.
        /// </summary>
        private float IntegrateMainTimeScale(float a, float b)
        {
            if (b <= a)
                return 0f;

            Interpolable tsTrack = GetTimeScaleTrackCached();
            if (tsTrack == null || tsTrack.keyframes.Count == 0 || _timeScaleTrackIsSimple)
                return EvaluateMainTimeScaleAt(a) * (b - a);

            // Piecewise over timeScale knots in [a,b] + endpoints; 8 substeps per segment for bake/play accuracy
            var points = new List<float>(tsTrack.keyframes.Count + 2);
            points.Add(a);
            points.Add(b);
            foreach (KeyValuePair<float, Keyframe> kf in tsTrack.keyframes)
            {
                if (kf.Key > a && kf.Key < b)
                    points.Add(kf.Key);
            }
            points.Sort();
            for (int i = points.Count - 1; i > 0; i--)
            {
                if (Mathf.Abs(points[i] - points[i - 1]) < 1e-7f)
                    points.RemoveAt(i);
            }

            float sum = 0f;
            const int subSteps = 8;
            for (int i = 0; i < points.Count - 1; i++)
            {
                float t0 = points[i];
                float t1 = points[i + 1];
                float seg = t1 - t0;
                if (seg <= 0f)
                    continue;
                float acc = 0f;
                for (int s = 0; s <= subSteps; s++)
                {
                    float t = t0 + seg * (s / (float)subSteps);
                    float w = (s == 0 || s == subSteps) ? 0.5f : 1f;
                    acc += w * EvaluateTimeScaleTrackAt(t);
                }
                sum += (acc / subSteps) * seg;
            }
            return sum;
        }

        /// <summary>
        /// Precompute G(phase)=∫_0^phase dθ/L for a region. L from timeScale track in [from,to].
        /// </summary>
        private void BuildRegionScaleLut(TagLoopRegion region)
        {
            float D = region.to - region.from;
            if (D <= 1e-8f)
            {
                region.scaleSimple = true;
                region.gLut = null;
                region.gTotal = 0f;
                region.lutSize = 0;
                return;
            }

            GetTimeScaleTrackCached();
            const int n = 128; // resolution of LUT
            region.lutSize = n;
            region.gLut = new float[n + 1];
            region.gLut[0] = 0f;
            region.scaleSimple = true;

            float dp = D / n;
            for (int i = 0; i < n; i++)
            {
                float p0 = i * dp;
                float p1 = (i + 1) * dp;
                float L0 = EvaluateTimeScaleTrackAt(region.from + p0);
                float L1 = EvaluateTimeScaleTrackAt(region.from + p1);
                if (L0 < 1e-4f) L0 = 1e-4f;
                if (L1 < 1e-4f) L1 = 1e-4f;
                if (Mathf.Abs(L0 - 1f) > 0.0001f || Mathf.Abs(L1 - 1f) > 0.0001f)
                    region.scaleSimple = false;
                // trapezoid on 1/L
                float dG = 0.5f * (1f / L0 + 1f / L1) * dp;
                region.gLut[i + 1] = region.gLut[i] + dG;
            }
            region.gTotal = region.gLut[n];
            if (region.gTotal <= 1e-12f)
            {
                region.scaleSimple = true;
                region.gTotal = D;
            }
        }

        /// <summary>
        /// Map axis progress → phase in [0,D) using precomputed G LUT (or % D if simple).
        /// </summary>
        private float MapProgressThroughLoopRegion(TagLoopRegion reg, float D, float progress)
        {
            if (reg.scaleSimple || reg.gLut == null || reg.lutSize <= 0)
            {
                float phase = progress % D;
                if (phase < 0f)
                    phase += D;
                return phase;
            }

            float gD = reg.gTotal;
            if (gD <= 1e-12f)
                return 0f;

            float target = progress % gD;
            if (target < 0f)
                target += gD;

            // Binary search on LUT
            int lo = 0, hi = reg.lutSize;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (reg.gLut[mid] < target)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            int i = Mathf.Clamp(lo, 1, reg.lutSize);
            float g0 = reg.gLut[i - 1];
            float g1 = reg.gLut[i];
            float seg = g1 - g0;
            float frac = seg <= 1e-12f ? 0f : (target - g0) / seg;
            float dp = D / reg.lutSize;
            return ((i - 1) + frac) * dp;
        }

        /// <summary>
        /// G(phase) via LUT (for bake inverse).
        /// </summary>
        private float EvaluateRegionG(TagLoopRegion reg, float D, float phase)
        {
            phase = Mathf.Clamp(phase, 0f, D);
            if (reg.scaleSimple || reg.gLut == null || reg.lutSize <= 0)
                return phase;
            float u = phase / D * reg.lutSize;
            int i = Mathf.Clamp(Mathf.FloorToInt(u), 0, reg.lutSize - 1);
            float frac = u - i;
            return Mathf.Lerp(reg.gLut[i], reg.gLut[i + 1], frac);
        }

        private const float BakeTimeEpsilon = 1e-4f;

        private void SaveSceneBeforeBake()
        {
            try
            {
#if KOIKATSU || AISHOUJO || HONEYSELECT2 || SUNSHINE
                using (StringWriter stringWriter = new StringWriter())
                using (XmlTextWriter xmlWriter = new XmlTextWriter(stringWriter))
                {
                    xmlWriter.WriteStartElement("root");
                    SceneWrite(null, xmlWriter);
                    xmlWriter.WriteEndElement();

                    PluginData data = new PluginData();
                    data.version = _saveVersion;
                    data.data.Add("sceneInfo", stringWriter.ToString());
                    ExtendedSave.SetSceneExtendedDataById(_extSaveKey, data);
                }
#else
                using (StringWriter stringWriter = new StringWriter())
                using (XmlTextWriter xmlWriter = new XmlTextWriter(stringWriter))
                {
                    xmlWriter.WriteStartElement("root");
                    SceneWrite(null, xmlWriter);
                    xmlWriter.WriteEndElement();
                }
#endif
            }
            catch (Exception e)
            {
                LoopLog("Bake: auto-save failed: " + e.Message);
                Logger.LogError(e);
                throw;
            }
        }

        /// <summary>
        /// Bake one tag: expand loop keyframes onto the main timeline for all subscribed tracks.
        /// Keeps loop config; skips existing keys; variable main timescale via integral inverse.
        /// </summary>
        private void BakeLoopTag(string tag, float onlyStat = float.NaN)
        {
            tag = Interpolable.NormalizeTag(tag);
            if (tag.Length == 0)
            {
                LoopLog("Bake aborted: empty tag.");
                return;
            }

            try
            {
                SaveSceneBeforeBake();
            }
            catch
            {
                LoopLog("Bake aborted: could not save scene first.");
                return;
            }

            var regions = BuildTagLoopRegions();
            TagLoopRegion region;
            if (regions.TryGetValue(tag, out region) == false || region.valid == false)
            {
                LoopLog("Bake aborted: tag [" + tag + "] has no valid from/to (" + (region != null ? region.error : "missing") + ").");
                ShowToast("无法烘焙: 循环组缺少有效的 From/To 标记");
                return;
            }

            float D = region.to - region.from;
            if (D <= 1e-8f)
            {
                LoopLog("Bake aborted: empty loop duration for [" + tag + "].");
                ShowToast("无法烘焙: 循环区间为空");
                return;
            }

            var windows = new List<KeyValuePair<float, float>>();
            if (region.stats.Count == 0)
            {
                LoopLog("Bake aborted: no loop_stat for [" + tag + "].");
                ShowToast("无法烘焙: 没有激活(Start)标记");
                return;
            }
            region.stats.Sort();
            region.ends.Sort();
            for (int si = 0; si < region.stats.Count; si++)
            {
                float st = region.stats[si];
                if (st < region.from)
                    continue;
                float en = _duration;
                for (int ei = 0; ei < region.ends.Count; ei++)
                {
                    if (region.ends[ei] > st)
                    {
                        en = region.ends[ei];
                        break;
                    }
                }
                if (en > st)
                    windows.Add(new KeyValuePair<float, float>(st, en));
            }
            if (float.IsNaN(onlyStat) == false)
                windows.RemoveAll(w => Mathf.Abs(w.Key - onlyStat) > 1e-4f);
            if (windows.Count == 0)
            {
                LoopLog("Bake aborted: no valid stat/end window for [" + tag + "].");
                ShowToast("无法烘焙: 该激活标记没有有效的 Start~End 区间");
                return;
            }

            var tracks = new List<Interpolable>();
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                if (interp.HasTag(tag) == false)
                    continue;
                tracks.Add(interp);
            }

            int tracksSkippedConflict = 0, tracksNoSource = 0;
            var plan = new Dictionary<Interpolable, SortedList<float, Keyframe>>();

            foreach (Interpolable track in tracks)
            {
                string trackName = string.IsNullOrEmpty(track.alias) ? track.name : track.alias;
                bool conflict = false;
                foreach (string other in track.tags)
                {
                    string o = Interpolable.NormalizeTag(other);
                    if (o == tag)
                        continue;
                    TagLoopRegion or;
                    if (regions.TryGetValue(o, out or) == false || or.valid == false)
                        continue;
                    foreach (var w in windows)
                    {
                        float st;
                        if (IsTagActiveAt(or, (w.Key + w.Value) * 0.5f, out st))
                        {
                            conflict = true;
                            break;
                        }
                    }
                    if (conflict)
                        break;
                }
                if (conflict)
                {
                    tracksSkippedConflict++;
                    continue;
                }

                var source = new List<KeyValuePair<float, Keyframe>>();
                Keyframe atFrom = null, atTo = null;
                float fromT = region.from, toT = region.to;
                foreach (KeyValuePair<float, Keyframe> kf in track.keyframes)
                {
                    if (kf.Key < fromT - BakeTimeEpsilon || kf.Key > toT + BakeTimeEpsilon)
                        continue;
                    if (Mathf.Abs(kf.Key - fromT) <= BakeTimeEpsilon)
                        atFrom = kf.Value;
                    else if (Mathf.Abs(kf.Key - toT) <= BakeTimeEpsilon)
                        atTo = kf.Value;
                    else if (kf.Key > fromT && kf.Key < toT)
                        source.Add(kf);
                }
                // Coincident from/to: prefer start (from)
                Keyframe phase0 = atFrom != null ? atFrom : atTo;
                if (phase0 != null)
                    source.Insert(0, new KeyValuePair<float, Keyframe>(fromT, phase0));

                if (source.Count == 0)
                {
                    tracksNoSource++;
                    continue;
                }

                SortedList<float, Keyframe> trackPlan = null;
                foreach (var w in windows)
                {
                    float stat = w.Key;
                    float end = w.Value;
                    // One progress LUT per window — O(lutSize) build, O(log) invert (avoids freeze)
                    float[] tLut;
                    float[] pLut;
                    float maxProgress;
                    BuildMainProgressLut(stat, end, out tLut, out pLut, out maxProgress);
                    float gD = region.scaleSimple ? D : (region.gTotal > 1e-12f ? region.gTotal : D);
                    if (maxProgress <= 0f || gD <= 1e-12f)
                        continue;

                    int maxCycles = Mathf.FloorToInt(maxProgress / gD) + 1;
                    // Soft safety: still accurate, prevents pathological multi-hour freezes
                    if (maxCycles > 100000)
                        maxCycles = 100000;

                    foreach (KeyValuePair<float, Keyframe> src in source)
                    {
                        float phase = src.Key - fromT;
                        if (phase < 0f)
                            phase = 0f;
                        if (phase >= D)
                            phase = phase % D;
                        float gPhase = EvaluateRegionG(region, D, phase);

                        for (int n = 0; n <= maxCycles; n++)
                        {
                            float targetElapsed = gPhase + n * gD;
                            if (targetElapsed > maxProgress + BakeTimeEpsilon)
                                break;
                            float T;
                            if (InvertMainProgressLut(tLut, pLut, targetElapsed, out T) == false)
                                continue;
                            if (T < stat - BakeTimeEpsilon || T > end + BakeTimeEpsilon)
                                continue;
                            // 保护循环源区间 [from,to] 内的原始帧 (例如 Start==To 时的 To 边界帧), 不覆盖也不打烘焙标记
                            if (T >= region.from - BakeTimeEpsilon && T <= region.to + BakeTimeEpsilon)
                                continue;

                            if (trackPlan == null)
                            {
                                trackPlan = new SortedList<float, Keyframe>();
                                plan[track] = trackPlan;
                            }
                            trackPlan[T] = src.Value;
                        }
                    }
                }

            }

            int overwriteCount = 0;
            foreach (KeyValuePair<Interpolable, SortedList<float, Keyframe>> planPair in plan)
            {
                foreach (KeyValuePair<float, Keyframe> entry in planPair.Value)
                {
                    float existingDummy;
                    if (FindNearKeyTime(planPair.Key, entry.Key, BakeTimeEpsilon, out existingDummy))
                        overwriteCount++;
                }
            }
            if (plan.Count == 0)
            {
                LoopLog("Bake [" + tag + "] nothing to write: conflict " + tracksSkippedConflict + ", noSource " + tracksNoSource + ".");
                ShowToast("没有可烘焙的帧 (冲突 " + tracksSkippedConflict + ", 无源帧 " + tracksNoSource + ")");
                return;
            }

            if (overwriteCount > 0)
            {
                UIUtility.DisplayConfirmationDialog(result =>
                {
                    if (result)
                        ApplyBakePlan(tag, plan, tracks.Count, tracksSkippedConflict, tracksNoSource, windows.Count);
                }, "此烘焙会覆盖 " + overwriteCount + " 个时间点上的已有帧 (原值将被替换)，是否继续？");
                return;
            }
            ApplyBakePlan(tag, plan, tracks.Count, tracksSkippedConflict, tracksNoSource, windows.Count);
        }

        private void ApplyBakePlan(string tag, Dictionary<Interpolable, SortedList<float, Keyframe>> plan, int trackTotal, int skippedConflict, int noSource, int windowsCount)
        {
            int totalAdded = 0, totalOverwritten = 0, tracksBaked = 0;
            foreach (KeyValuePair<Interpolable, SortedList<float, Keyframe>> planPair in plan)
            {
                Interpolable track = planPair.Key;
                int added = 0, overwritten = 0;
                foreach (KeyValuePair<float, Keyframe> entry in planPair.Value)
                {
                    Keyframe src = entry.Value;
                    AnimationCurve curveCopy = new AnimationCurve(src.curve.keys);
                    Keyframe nk = new Keyframe(src.value, track, curveCopy);
                    nk.baked = true;
                    nk.bakedTag = tag;

                    float existing;
                    if (FindNearKeyTime(track, entry.Key, BakeTimeEpsilon, out existing))
                    {
                        track.keyframes.Remove(existing);
                        track.keyframes.Add(existing, nk);
                        overwritten++;
                    }
                    else
                    {
                        track.keyframes.Add(entry.Key, nk);
                        added++;
                    }
                }
                totalAdded += added;
                totalOverwritten += overwritten;
                if (added > 0 || overwritten > 0)
                    tracksBaked++;
            }

            UpdateGrid();
            UpdateInterpolablesView();
            LoopLog("Bake [" + tag + "] done: tracks " + tracksBaked + "/" + trackTotal
                + ", +keys " + totalAdded
                + ", overwritten " + totalOverwritten
                + ", conflict " + skippedConflict
                + ", noSource " + noSource
                + ", windows " + windowsCount
                + ". Loop config kept.");
            ShowToast("烘焙完成: 新增 " + totalAdded + " 帧, 覆盖 " + totalOverwritten + " 帧");
            LoopGroupEditorRefresh();
        }

        private bool FindNearKeyTime(Interpolable track, float t, float eps, out float found)
        {
            found = 0f;
            foreach (KeyValuePair<float, Keyframe> kf in track.keyframes)
            {
                if (Mathf.Abs(kf.Key - t) <= eps)
                {
                    found = kf.Key;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Build cumulative main-scale progress LUT on [stat,end] for fast bake invert.
        /// </summary>
        private void BuildMainProgressLut(float stat, float end, out float[] tLut, out float[] pLut, out float maxProgress)
        {
            const int segments = 256; // accuracy vs speed balance
            int n = segments;
            if (end <= stat)
            {
                tLut = new float[] { stat };
                pLut = new float[] { 0f };
                maxProgress = 0f;
                return;
            }

            // Include timeScale knots in range for better accuracy
            var knots = new List<float>();
            knots.Add(stat);
            knots.Add(end);
            Interpolable ts = GetTimeScaleTrackCached();
            if (ts != null)
            {
                foreach (KeyValuePair<float, Keyframe> kf in ts.keyframes)
                {
                    if (kf.Key > stat && kf.Key < end)
                        knots.Add(kf.Key);
                }
            }
            knots.Sort();
            for (int i = knots.Count - 1; i > 0; i--)
            {
                if (Mathf.Abs(knots[i] - knots[i - 1]) < 1e-7f)
                    knots.RemoveAt(i);
            }

            // Uniform densify between knots up to ~segments samples
            var times = new List<float>();
            int budget = Mathf.Max(n, knots.Count * 2);
            for (int k = 0; k < knots.Count - 1; k++)
            {
                float a = knots[k];
                float b = knots[k + 1];
                int steps = Mathf.Max(1, Mathf.RoundToInt(budget * (b - a) / (end - stat)));
                if (steps > 64) steps = 64;
                for (int s = 0; s < steps; s++)
                    times.Add(a + (b - a) * (s / (float)steps));
            }
            times.Add(end);
            for (int i = times.Count - 1; i > 0; i--)
            {
                if (Mathf.Abs(times[i] - times[i - 1]) < 1e-8f)
                    times.RemoveAt(i);
            }

            tLut = times.ToArray();
            pLut = new float[tLut.Length];
            pLut[0] = 0f;
            for (int i = 0; i < tLut.Length - 1; i++)
            {
                float a = tLut[i];
                float b = tLut[i + 1];
                // trapezoid on M
                float ma = EvaluateMainTimeScaleAt(a);
                float mb = EvaluateMainTimeScaleAt(b);
                pLut[i + 1] = pLut[i] + 0.5f * (ma + mb) * (b - a);
            }
            maxProgress = pLut[pLut.Length - 1];
        }

        /// <summary>
        /// Invert progress LUT: find T such that progress(T) ≈ targetProgress.
        /// </summary>
        private bool InvertMainProgressLut(float[] tLut, float[] pLut, float targetProgress, out float resultT)
        {
            resultT = tLut[0];
            if (tLut == null || pLut == null || tLut.Length == 0)
                return false;
            if (targetProgress < -BakeTimeEpsilon)
                return false;
            if (targetProgress <= BakeTimeEpsilon)
            {
                resultT = tLut[0];
                return true;
            }
            if (targetProgress > pLut[pLut.Length - 1] + BakeTimeEpsilon)
                return false;

            int lo = 0, hi = pLut.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (pLut[mid] < targetProgress)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            int i = Mathf.Clamp(lo, 1, pLut.Length - 1);
            float p0 = pLut[i - 1];
            float p1 = pLut[i];
            float seg = p1 - p0;
            float frac = seg <= 1e-12f ? 0f : (targetProgress - p0) / seg;
            resultT = Mathf.Lerp(tLut[i - 1], tLut[i], frac);
            return true;
        }

        private float GetEffectiveTime(Interpolable interp, float globalTime)
        {
            var regions = BuildTagLoopRegions();
            float sample;
            float from, to;
            if (TryGetLoopSampleTime(interp, globalTime, regions, out sample, out from, out to))
                return sample;
            return globalTime;
        }

        private static Color ColorForTag(string tag)
        {
            unchecked
            {
                int hash = tag != null ? tag.GetHashCode() : 0;
                float h = ((hash & 0x7fffffff) % 360) / 360f;
                return Color.HSVToRGB(h, 0.55f, 0.95f);
            }
        }

        private void DrawLoopRegionOverlays()
        {
            Dictionary<string, TagLoopRegion> regions = BuildTagLoopRegions();
            int index = 0;
            float gridWidth = _baseGridWidth * _zoomLevel * _duration / 10f;

            foreach (KeyValuePair<string, TagLoopRegion> pair in regions)
            {
                if (pair.Value.valid == false)
                    continue;

                RawImage img;
                if (index < _loopRegionOverlays.Count)
                    img = _loopRegionOverlays[index];
                else
                {
                    img = UIUtility.CreateRawImage("LoopRegion", _keyframesContainer != null ? _keyframesContainer : _miscContainer);
                    img.raycastTarget = false;
                    _loopRegionOverlays.Add(img);
                }
                img.gameObject.SetActive(true);
                LoopGroupDefinition loopGroupDef = FindLoopGroupByTagKey(pair.Key);
                Color c = loopGroupDef != null ? GetLoopGroupColor(loopGroupDef) : ColorForTag(pair.Key);
                // 填充压得很淡(只做底色提示)，边界用更亮更实的一条线挑出来
                Color fill = c;
                fill.a = 0.10f;
                img.color = fill;

                float x0 = pair.Value.from * gridWidth / _duration;
                float x1 = pair.Value.to * gridWidth / _duration;
                RectTransform rt = img.rectTransform;
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(x0, 0f);
                rt.sizeDelta = new Vector2(Mathf.Max(1f, x1 - x0), 0f);

                Color edge = Color.Lerp(c, Color.white, 0.35f);
                edge.a = 0.85f;
                ThmLoopRegionBorders(rt, edge);
                index++;
            }

            for (; index < _loopRegionOverlays.Count; index++)
                _loopRegionOverlays[index].gameObject.SetActive(false);
        }

        private float ParseTime(string timeString)
        {
            string[] timeComponents = timeString.Split(':');
            if (timeComponents.Length != 2)
                return -1;
            int minutes;
            if (int.TryParse(timeComponents[0], out minutes) == false || minutes < 0)
                return -1;
            float seconds;
            if (float.TryParse(timeComponents[1], out seconds) == false)
                return -1;
            return minutes * 60 + seconds;
        }

        // Estimate the real time duration when timescale changes from startTimescale to endTimescale over duration according to curve.
        private static float IntegrateTimescaleReciprocal(AnimationCurve curve, float startTimescale, float endTimescale, float duration)
        {
            const int STEPS_PER_SECOND = 20;
            int steps = Mathf.FloorToInt(STEPS_PER_SECOND * duration);
            steps = Math.Max(steps, STEPS_PER_SECOND);

            Func<float, float> reciprocal = (t) =>
            {
                float value = startTimescale + curve.Evaluate(t) * (endTimescale - startTimescale);
                return Mathf.Approximately(value, 0f) ? 0f : 1f / value;
            };

            float total = 0f;
            float dt = 1f / steps;

            for (int i = 0; i < steps; i++)
            {
                float t = i * dt;

                float k1 = dt * reciprocal(t);
                float k2 = dt * reciprocal(t + dt / 2);
                float k3 = dt * reciprocal(t + dt / 2);
                float k4 = dt * reciprocal(t + dt);

                total += (k1 + 2 * k2 + 2 * k3 + k4) / 6;
            }

            return total * duration;
        }

        #region Main Window
        private void UpdateCursor()
        {
            _cursor.anchoredPosition = new Vector2((_playbackTime * _grid.rect.width) / _duration, _cursor.anchoredPosition.y);
            UpdateCursor2();
            _timeInputField.text = $"{Mathf.FloorToInt(_playbackTime / 60):00}:{(_playbackTime % 60):00.000}";
        }

        private void UpdateDesiredFrameRate(string s)
        {
            int res;
            if (int.TryParse(_frameRateInputField.text, out res) && res >= 1)
                _desiredFrameRate = res;
            _frameRateInputField.text = _desiredFrameRate.ToString();
        }

        private void UpdatePlaybackTime(string s)
        {
            if (_isPlaying == false)
            {
                float time = ParseTime(_timeInputField.text);
                if (time < 0)
                    return;
                SeekPlaybackTime(time % _duration);
            }
        }

        private void UpdateDuration(string s)
        {
            float time = ParseTime(_durationInputField.text);
            if (time < 0)
                return;
            _duration = time;
            UpdateGrid();
        }

        private void UpdateBlockLength(string arg0)
        {
            float res;
            if (float.TryParse(_blockLengthInputField.text, out res) && res >= 0.01f)
            {
                _blockLength = res;
                UpdateGrid();
            }
            _blockLengthInputField.text = _blockLength.ToString();
        }

        private void UpdateDivisions(string arg0)
        {
            int res;
            if (int.TryParse(_divisionsInputField.text, out res) && res >= 1)
            {
                _divisions = res;
                UpdateGridMaterial();
            }
            _divisionsInputField.text = _divisions.ToString();
        }

        private void UpdateSpeed(string arg0)
        {
            float s;
            if (float.TryParse(_speedInputField.text, out s) && s >= 0)
                Time.timeScale = s;
        }

        private void ZoomOut()
        {
            _zoomLevel -= 0.05f * _zoomLevel;
            if (_zoomLevel < 0.1f)
                _zoomLevel = 0.1f;
            float position = _horizontalScrollView.horizontalNormalizedPosition;
            UpdateGrid();
            _horizontalScrollView.horizontalNormalizedPosition = position;
        }

        private void ZoomIn()
        {
            _zoomLevel += 0.05f * _zoomLevel;
            if (_zoomLevel > 64f)
                _zoomLevel = 64f;
            float position = _horizontalScrollView.horizontalNormalizedPosition;
            UpdateGrid();
            _horizontalScrollView.horizontalNormalizedPosition = position;
        }

        private void ToggleHelp()
        {
            _helpPanel.gameObject.SetActive(!_helpPanel.gameObject.activeSelf);
        }

        private void InterpolablesSearch(string arg0)
        {
            UpdateFilterRegex(arg0);
            UpdateInterpolablesView();
            _verticalScrollView.verticalNormalizedPosition = 1f;    // Reset scroll position
        }

        private void UpdateFilterRegex( string filterText )
        {
            filterText = filterText.Trim();

            if ( string.IsNullOrEmpty(filterText) )
            {
                _interpolablesSearchRegex = new Regex(".*", RegexOptions.IgnoreCase);
                return;
            }

            var filters = filterText.Split('|');
            StringBuilder builder = new StringBuilder();
            
            for( int i = 0; i < filters.Length; ++i )
            {
                var filter = filters[i].Trim();

                if (string.IsNullOrEmpty(filter))
                    continue;

                if (builder.Length > 0)
                    builder.Append('|');

                var fs = filter.Split('&', ',')
                    .Select(s => Regex.Escape(s.Trim()).Replace("\\?", ".").Replace("\\*", ".*"))
                    .Where(s => s.Length > 0)
                    .ToArray();

                if (fs.Length <= 0)
                    continue;

                int[] indices = new int[fs.Length];
                for (int j = 0; j < indices.Length; ++j) indices[j] = j;

                //Reorder the filter keywords so that they can be entered in any order.
                while (true)
                {
                    builder.Append("(");

                    for (int j = 0; j < fs.Length; ++j)
                    {
                        builder.Append(".*");
                        builder.Append(fs[indices[j]]);
                    }

                    builder.Append(".*)");

                    if (NextPermutation(indices))
                        builder.Append('|');
                    else
                        break;
                }
            }

            try
            {
                if (builder.Length > 0)
                {
                    _interpolablesSearchRegex = new Regex(builder.ToString(), RegexOptions.IgnoreCase);
                    return;
                }   
            }
            catch( System.Exception e )
            {
                Logger.LogError(e);
            }

            _interpolablesSearchRegex = new Regex(".*", RegexOptions.IgnoreCase);
        }

        private static bool NextPermutation(int[] array)
        {
            int i = array.Length - 2;
            while (i >= 0 && array[i] >= array[i + 1])
            {
                i--;
            }

            if (i < 0)
            {
                return false;
            }

            int j = array.Length - 1;
            while (array[j] <= array[i])
            {
                j--;
            }

            int tmp = array[i];
            array[i] = array[j];
            array[j] = tmp;

            Array.Reverse(array, i + 1, array.Length - (i + 1));
            return true;
        }

        private bool IsFilterInterpolationMatch( InterpolableModel interpolableModel )
        {
            if( interpolableModel is Interpolable interporable && _interpolablesSearchRegex.IsMatch(interporable.alias) )
                return true;

            return _interpolablesSearchRegex.IsMatch(interpolableModel.name);
        }

        private void UpdateInterpolablesView()
        {
            bool showAll = _allToggle.isOn;
            int interpolableDisplayIndex = 0;
            int headerDisplayIndex = 0;
            //Dictionary<int, Interpolable> usedInterpolables = new Dictionary<int, Interpolable>();
            _gridHeights.Clear();
            float height = 0;
            UpdateInterpolablesViewTree(_interpolablesTree.tree, showAll, ref interpolableDisplayIndex, ref headerDisplayIndex, ref height);
            int interpolableModelDisplayIndex = 0;
            foreach (KeyValuePair<string, List<InterpolableModel>> ownerPair in _interpolableModelsDictionary.OrderBy(p => _hardCodedOwnerOrder.TryGetValue(p.Key, out int order) ? order : int.MaxValue))
            {
                HeaderDisplay header = GetHeaderDisplay(headerDisplayIndex);
                header.gameObject.transform.SetAsLastSibling();
                header.container.offsetMin = Vector2.zero;
                header.group = null;
                header.name.text = ownerPair.Key;
                // 复用同一个对象池，所以每次都重新按“模型区块组头”上色
                ThmStyleModelSectionHeader(header.container, header.name);
                height += interpolableHeight;
                _gridHeights.Add(height);

                if (header.expanded)
                {
                    foreach (InterpolableModel model in ownerPair.Value)
                    {
                        //Interpolable usedInterpolable;
                        if ( /*usedInterpolables.TryGetValue(model.GetHashCode(), out usedInterpolable) ||*/ model.IsCompatibleWithTarget(_selectedOCI) == false)
                            continue;

                        if (!IsFilterInterpolationMatch(model))
                            continue;

                        InterpolableModelDisplay display = GetInterpolableModelDisplay(interpolableModelDisplayIndex);
                        display.gameObject.transform.SetAsLastSibling();
                        display.model = model;
                        display.name.text = model.name;
                        ThmStyleModelRow(display.gameObject.transform, display.name);
                        display.layoutElement.preferredHeight = interpolableHeight;
                        height += interpolableHeight;
                        _gridHeights.Add(height);
                        ++interpolableModelDisplayIndex;
                    }
                }

                ++headerDisplayIndex;
            }

            for (; headerDisplayIndex < _displayedOwnerHeader.Count; headerDisplayIndex++)
                _displayedOwnerHeader[headerDisplayIndex].gameObject.SetActive(false);

            for (; interpolableDisplayIndex < _displayedInterpolables.Count; ++interpolableDisplayIndex)
            {
                InterpolableDisplay display = _displayedInterpolables[interpolableDisplayIndex];
                display.gameObject.SetActive(false);
                display.gridBackground.gameObject.SetActive(false);
            }

            for (; interpolableModelDisplayIndex < _displayedInterpolableModels.Count; ++interpolableModelDisplayIndex)
                _displayedInterpolableModels[interpolableModelDisplayIndex].gameObject.SetActive(false);

            UpdateInterpolableSelection();

            this.ExecuteDelayed2(UpdateGrid);

            this.ExecuteDelayed2(UpdateSeparators, 2);

            _toolbarButton?.UpdateButton();
        }

        private void UpdateInterpolablesViewTree(List<INode> nodes, bool showAll, ref int interpolableDisplayIndex, ref int headerDisplayIndex, ref float height, int indent = 0)
        {
            foreach (INode node in nodes)
            {
                switch (node.type)
                {
                    case INodeType.Leaf:
                        Interpolable interpolable = ((LeafNode<Interpolable>)node).obj;
                        if (ShouldShowInterpolable(interpolable, showAll) == false)
                            continue;

                        InterpolableDisplay display = GetInterpolableDisplay(interpolableDisplayIndex);
                        display.gameObject.transform.SetAsLastSibling();
                        display.container.offsetMin = new Vector2(indent, 0f);
                        display.interpolable = (LeafNode<Interpolable>)node;
                        display.group.alpha = interpolable.useOciInHash == false || interpolable.oci != null && interpolable.oci == _selectedOCI ? 1f : 0.75f;
                        display.enabled.onValueChanged = new Toggle.ToggleEvent();
                        display.enabled.isOn = interpolable.enabled;
                        display.enabled.onValueChanged.AddListener(b => interpolable.enabled = display.enabled.isOn);
                        if (string.IsNullOrEmpty(interpolable.alias))
                        {
                            if (showAll && interpolable.oci != null && ReferenceEquals(interpolable.parameter, interpolable.oci.guideObject) == false)
                                display.name.text = interpolable.name + " (" + interpolable.oci.guideObject.transformTarget.name + ")";
                            else
                                display.name.text = interpolable.name;
                        }
                        else
                            display.name.text = interpolable.alias;

                        if (interpolable.tags != null && interpolable.tags.Count > 0)
                            display.name.text += " [" + DescribeTagList(interpolable.tags) + "]";
                        if (interpolable.IsLoopConfigTrack())
                            display.name.text += " ⚙";
                        display.gridBackground.gameObject.SetActive(true);
                        display.gridBackground.rectTransform.SetRect(new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -height - interpolableHeight), new Vector2(0f, -height));
                        UpdateInterpolableColor(display, interpolable.color);
                        display.layoutElement.preferredHeight = interpolableHeight;
                        height += interpolableHeight;
                        _gridHeights.Add(height);
                        ++interpolableDisplayIndex;
                        break;
                    case INodeType.Group:
                        GroupNode<InterpolableGroup> group = (GroupNode<InterpolableGroup>)node;

                        if (_interpolablesTree.Any(group, leafNode => ShouldShowInterpolable(leafNode.obj, showAll)) == false)
                            break;

                        HeaderDisplay headerDisplay = GetHeaderDisplay(headerDisplayIndex, true);
                        headerDisplay.gameObject.transform.SetAsLastSibling();
                        headerDisplay.container.offsetMin = new Vector2(indent, 0f);
                        headerDisplay.group = (GroupNode<InterpolableGroup>)node;
                        headerDisplay.name.text = group.obj.name;
                        // 分组层级：按缩进深度上色 + 左侧层级色条
                        ThmApplyGroupHeader(headerDisplay, indent);
                        height += Math.Max(interpolableHeight * 2f / 3f, _interpolableMinHeight);
                        _gridHeights.Add(height);
                        ++headerDisplayIndex;
                        if (group.obj.expanded)
                            UpdateInterpolablesViewTree(((GroupNode<InterpolableGroup>)node).children, showAll, ref interpolableDisplayIndex, ref headerDisplayIndex, ref height, indent + ThmIndentStep);
                        break;
                }
            }
        }

        private bool ShouldShowInterpolable(Interpolable interpolable, bool showAll)
        {
            if (showAll == false && ((interpolable.oci != null && interpolable.oci != _selectedOCI) || !interpolable.ShouldShow()))
                return false;
            //if (usedInterpolables.ContainsKey(interpolable.GetBaseHashCode()) == false)
            //    usedInterpolables.Add(interpolable.GetBaseHashCode(), interpolable);

            if (!IsFilterInterpolationMatch(interpolable))
                return false;
            return true;
        }

        private void UpdateInterpolableColor(InterpolableDisplay display, Color c)
        {
            ThmApplyTrackColor(display, c);
        }

        private void UpdateSeparators()
        {
            int i = 0;
            foreach (float height in _gridHeights)
            {
                RawImage separator;
                if (i < _interpolableSeparators.Count)
                    separator = _interpolableSeparators[i];
                else
                {
                    separator = UIUtility.CreateRawImage("Separator", _miscContainer);
                    separator.color = ThmSeparator;
                    _interpolableSeparators.Add(separator);
                }
                separator.gameObject.SetActive(true);
                separator.rectTransform.SetRect(new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -height - 1.5f), new Vector2(0f, -height + 1.5f));

                ++i;
            }

            //for (int y = _interpolableHeight; y < this._verticalScrollView.content.rect.height; y += _interpolableHeight)
            //{
            //    RawImage separator;
            //    if (i < this._interpolableSeparators.Count)
            //        separator = this._interpolableSeparators[i];
            //    else
            //    {
            //        separator = UIUtility.CreateRawImage("Separator", this._miscContainer);
            //        separator.color = new Color(0f, 0f, 0f, 0.5f);
            //        this._interpolableSeparators.Add(separator);
            //    }
            //    separator.gameObject.SetActive(true);
            //    separator.rectTransform.SetRect(new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -y - 1.5f), new Vector2(0f, -y + 1.5f));
            //    ++i;
            //}
            for (; i < _interpolableSeparators.Count; i++)
                _interpolableSeparators[i].gameObject.SetActive(false);
        }

        private InterpolableDisplay GetInterpolableDisplay(int i)
        {
            InterpolableDisplay display;
            if (i < _displayedInterpolables.Count)
                display = _displayedInterpolables[i];
            else
            {
                display = new InterpolableDisplay();
                display.gameObject = GameObject.Instantiate(_interpolablePrefab);
                display.gameObject.hideFlags = HideFlags.None;
                display.layoutElement = display.gameObject.GetComponent<LayoutElement>();
                display.group = display.gameObject.GetComponent<CanvasGroup>();
                display.container = (RectTransform)display.gameObject.transform.Find("Container");
                display.enabled = display.container.Find("Enabled").GetComponent<Toggle>();
                display.name = display.container.Find("Label").GetComponent<Text>();
                display.inputField = display.container.Find("InputField").GetComponent<InputField>();
                display.background = display.container.GetComponent<Image>();
                display.selectedOutline = display.container.Find("SelectedOutline").GetComponent<Image>();
                display.gridBackground = UIUtility.CreateRawImage($"Interpolable{i} Background", _miscContainer);
                display.background.material = new Material(display.background.material);

                display.gameObject.transform.SetParent(_verticalScrollView.content);
                display.gameObject.transform.localPosition = Vector3.zero;
                display.gameObject.transform.localScale = Vector3.one;
                display.gridBackground.transform.SetAsFirstSibling();
                display.gridBackground.raycastTarget = false;
                display.gridBackground.material = new Material(_keyframesBackgroundMaterial);
                display.inputField.gameObject.SetActive(false);
                display.container.gameObject.AddComponent<PointerDownHandler>().onPointerDown = (e) =>
                {
                    Interpolable interpolable = display.interpolable.obj;
                    switch (e.button)
                    {
                        case PointerEventData.InputButton.Left:
                            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                                SelectAddInterpolable(interpolable);
                            else if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                            {
                                Interpolable lastSelected = _selectedInterpolables.LastOrDefault();
                                if (lastSelected != null)
                                {
                                    Interpolable selectingNow = interpolable;
                                    int selectingNowIndex = _displayedInterpolables.FindIndex(elem => elem.interpolable.obj == selectingNow);
                                    int lastSelectedIndex = _displayedInterpolables.FindIndex(elem => elem.interpolable.obj == lastSelected);
                                    if (selectingNowIndex < lastSelectedIndex)
                                    {
                                        int temp = selectingNowIndex;
                                        selectingNowIndex = lastSelectedIndex;
                                        lastSelectedIndex = temp;
                                    }

                                    SelectAddInterpolable(_displayedInterpolables.Where((elem, index) => index > lastSelectedIndex && index < selectingNowIndex).Select(elem => elem.interpolable.obj).ToArray());
                                    SelectAddInterpolable(selectingNow);
                                }
                                else
                                    SelectAddInterpolable(interpolable);
                            }
                            else if (Input.GetKey(KeyCode.LeftAlt))
                            {
                                GuideObject linkedGuideObject = interpolable.parameter as GuideObject;
                                if (linkedGuideObject == null && interpolable.oci != null)
                                    linkedGuideObject = interpolable.oci.guideObject;
                                if (linkedGuideObject != null)
                                    GuideObjectManager.Instance.selectObject = linkedGuideObject;
                            }
                            else
                                SelectInterpolable(interpolable);

                            break;
                        case PointerEventData.InputButton.Middle:
                            if (Input.GetKey(KeyCode.LeftControl))
                                RemoveInterpolable(interpolable);
                            break;
                        case PointerEventData.InputButton.Right:
                            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)_ui.transform, e.position, e.pressEventCamera, out Vector2 localPoint))
                            {
                                if (_selectedInterpolables.Count == 0 || _selectedInterpolables.Contains(interpolable) == false)
                                    SelectInterpolable(interpolable);

                                List<Interpolable> currentlySelectedInterpolables = new List<Interpolable>(_selectedInterpolables);

                                List<AContextMenuElement> elements = new List<AContextMenuElement>();
                                if (currentlySelectedInterpolables.Count == 1)
                                {
                                    Interpolable selectedInterpolable = currentlySelectedInterpolables[0];
                                    GuideObject linkedGuideObject = selectedInterpolable.parameter as GuideObject;
                                    if (linkedGuideObject == null && selectedInterpolable.oci != null)
                                        linkedGuideObject = selectedInterpolable.oci.guideObject;

                                    if (linkedGuideObject != null)
                                    {
                                        elements.Add(new LeafElement()
                                        {
                                            icon = _linkSprite,
                                            text = "Select linked GuideObject",
                                            onClick = p => { GuideObjectManager.Instance.selectObject = linkedGuideObject; }
                                        });
                                    }

                                    elements.Add(new LeafElement()
                                    {
                                        icon = _renameSprite,
                                        text = "Rename",
                                        onClick = p =>
                                        {
                                            display.inputField.gameObject.SetActive(true);
                                            display.inputField.onEndEdit = new InputField.SubmitEvent();
                                            display.inputField.text = string.IsNullOrEmpty(selectedInterpolable.alias) ? selectedInterpolable.name : selectedInterpolable.alias;
                                            display.inputField.onEndEdit.AddListener(s =>
                                            {
                                                selectedInterpolable.alias = display.inputField.text.Trim();
                                                display.inputField.gameObject.SetActive(false);
                                                UpdateInterpolablesView();
                                            });
                                            display.inputField.ActivateInputField();
                                            display.inputField.Select();
                                        }
                                    });
                                }
                                else
                                {
                                    elements.Add(new LeafElement()
                                    {
                                        icon = _newFolderSprite,
                                        text = "Group together",
                                        onClick = p =>
                                        {
                                            _interpolablesTree.GroupTogether(currentlySelectedInterpolables, new InterpolableGroup() { name = "New Group" });
                                            UpdateInterpolablesView();
                                        }
                                    });
                                }
                                elements.Add(new LeafElement()
                                {
                                    icon = _selectAllSprite,
                                    text = "Select keyframes",
                                    onClick = p =>
                                    {
                                        List<KeyValuePair<float, Keyframe>> toSelect = new List<KeyValuePair<float, Keyframe>>();
                                        foreach (Interpolable selected in currentlySelectedInterpolables)
                                            toSelect.AddRange(selected.keyframes);
                                        SelectKeyframes(toSelect);
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _selectAllSprite,
                                    text = "Select keyframes before cursor",
                                    onClick = p =>
                                    {
                                        List<KeyValuePair<float, Keyframe>> toSelect = new List<KeyValuePair<float, Keyframe>>();
                                        float currentTime = _playbackTime % _duration;
                                        foreach (Interpolable selected in currentlySelectedInterpolables)
                                            toSelect.AddRange(selected.keyframes.Where(k => k.Key < currentTime));
                                        SelectKeyframes(toSelect);
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _selectAllSprite,
                                    text = "Select keyframes after cursor",
                                    onClick = p =>
                                    {
                                        List<KeyValuePair<float, Keyframe>> toSelect = new List<KeyValuePair<float, Keyframe>>();
                                        float currentTime = _playbackTime % _duration;
                                        foreach (Interpolable selected in currentlySelectedInterpolables)
                                            toSelect.AddRange(selected.keyframes.Where(k => k.Key >= currentTime));
                                        SelectKeyframes(toSelect);
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _colorSprite,
                                    text = "Color",
                                    onClick = p =>
                                    {
#if HONEYSELECT
                                        Studio.Studio.Instance.colorPaletteCtrl.visible = true;
                                        Studio.Studio.Instance.colorMenu.updateColorFunc = null;
                                        if (currentlySelectedInterpolables.Count == 1)
                                            Studio.Studio.Instance.colorMenu.SetColor(currentlySelectedInterpolables[0].color, UI_ColorInfo.ControlType.PickerRect);
                                        Studio.Studio.Instance.colorMenu.updateColorFunc = col =>
                                        {
                                            foreach (Interpolable interp in currentlySelectedInterpolables)
                                            {
                                                InterpolableDisplay disp = this._displayedInterpolables.Find(id => id.interpolable.obj == interp);
                                                interp.color = col;
                                                this.UpdateInterpolableColor(disp, col);
                                            }
                                        };
#elif KOIKATSU
                                        Studio.Studio.Instance.colorPalette.visible = false;
                                        Studio.Studio.Instance.colorPalette.Setup("Interpolable Color", currentlySelectedInterpolables[0].color, (col) =>
                                        {
                                            foreach (Interpolable interp in currentlySelectedInterpolables)
                                            {
                                                InterpolableDisplay disp = _displayedInterpolables.Find(id => id.interpolable.obj == interp);
                                                interp.color = col;
                                                UpdateInterpolableColor(disp, col);
                                            }
                                        }, true);

#endif
                                    }
                                });

                                elements.Add(new LeafElement()
                                {
                                    icon = _addSprite,
                                    text = currentlySelectedInterpolables.Count == 1 ? "Add keyframe at cursor" : "Add keyframes at cursor",
                                    onClick = p =>
                                    {
                                        float time = _playbackTime % _duration;
                                        KfUndoBatchBegin(currentlySelectedInterpolables);
                                        foreach (Interpolable selectedInterpolable in currentlySelectedInterpolables.ToArray())
                                            TryAddKeyframe(selectedInterpolable, time);
                                        KfUndoBatchEnd("Add keyframes");
                                        UpdateGrid();
                                    }
                                });
                                var treeGroups = GetInterpolablesTreeGroups(currentlySelectedInterpolables.Select(elem => (INode)_interpolablesTree.GetLeafNode(elem)).ToList());
                                if (treeGroups.Count > 0)
                                {
                                    elements.Add(new GroupElement()
                                    {
                                        icon = _addToFolderSprite,
                                        text = "Parent to",
                                        elements = treeGroups
                                    });
                                }
                                elements.Add(new LeafElement()
                                {
                                    icon = _checkboxSprite,
                                    text = currentlySelectedInterpolables.Count == 1 ? "Disable" : "Disable all",
                                    onClick = p =>
                                    {
                                        foreach (Interpolable selectedInterpolable in currentlySelectedInterpolables)
                                            selectedInterpolable.enabled = false;
                                        UpdateInterpolablesView();
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _checkboxCompositeSprite,
                                    text = currentlySelectedInterpolables.Count == 1 ? "Enable" : "Enable all",
                                    onClick = p =>
                                    {
                                        foreach (Interpolable selectedInterpolable in currentlySelectedInterpolables)
                                            selectedInterpolable.enabled = true;
                                        UpdateInterpolablesView();
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _chevronUpSprite,
                                    text = "Move up",
                                    onClick = p =>
                                    {
                                        _interpolablesTree.MoveUp(currentlySelectedInterpolables.Select(elem => (INode)_interpolablesTree.GetLeafNode(elem)));
                                        UpdateInterpolablesView();
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _chevronDownSprite,
                                    text = "Move down",
                                    onClick = p =>
                                    {
                                        _interpolablesTree.MoveDown(currentlySelectedInterpolables.Select(elem => (INode)_interpolablesTree.GetLeafNode(elem)));
                                        UpdateInterpolablesView();
                                    }
                                });
                                // === Tag loop controls (list on tracks only) ===
                                {
                                    elements.Add(new LeafElement()
                                    {
                                        icon = _renameSprite,
                                        text = "Edit Tags...",
                                        onClick = p =>
                                        {
                                            if (currentlySelectedInterpolables.Count == 0)
                                                return;
                                            Interpolable first = currentlySelectedInterpolables[0];
                                            display.inputField.gameObject.SetActive(true);
                                            display.inputField.onEndEdit = new InputField.SubmitEvent();
                                            display.inputField.text = Interpolable.FormatTagList(first.tags);
                                            display.inputField.onEndEdit.AddListener(s =>
                                            {
                                                foreach (Interpolable interp in currentlySelectedInterpolables)
                                                {
                                                    if (interp.IsLoopConfigTrack())
                                                        continue;
                                                    interp.SetTagsFromString(s);
                                                    NormalizeLoopTagAliases(interp);
                                                    LoopLog("Tags set on \"" + (string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias) + "\": [" + Interpolable.FormatTagList(interp.tags) + "]");
                                                }
                                                display.inputField.gameObject.SetActive(false);
                                                UpdateInterpolablesView();
                                            });
                                            display.inputField.ActivateInputField();
                                            display.inputField.Select();
                                        }
                                    });

                                    elements.Add(new LeafElement()
                                    {
                                        icon = _checkboxSprite,
                                        text = "Add Tag...",
                                        onClick = p =>
                                        {
                                            display.inputField.gameObject.SetActive(true);
                                            display.inputField.onEndEdit = new InputField.SubmitEvent();
                                            display.inputField.text = "";
                                            display.inputField.onEndEdit.AddListener(s =>
                                            {
                                                foreach (Interpolable interp in currentlySelectedInterpolables)
                                                {
                                                    if (interp.IsLoopConfigTrack())
                                                        continue;
                                                    if (interp.AddTag(s))
                                                    {
                                                        NormalizeLoopTagAliases(interp);
                                                        LoopLog("Add tag \"" + Interpolable.NormalizeTag(s) + "\" -> " + (string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias));
                                                    }
                                                }
                                                display.inputField.gameObject.SetActive(false);
                                                UpdateInterpolablesView();
                                            });
                                            display.inputField.ActivateInputField();
                                            display.inputField.Select();
                                        }
                                    });

                                    // Remove tag submenu from union of selected tags
                                    {
                                        var removeLeaves = new List<AContextMenuElement>();
                                        var union = new HashSet<string>();
                                        foreach (Interpolable interp in currentlySelectedInterpolables)
                                            foreach (string t in interp.tags)
                                                union.Add(Interpolable.NormalizeTag(t));
                                        foreach (string t in union.OrderBy(x => x))
                                        {
                                            string tagCopy = t;
                                            removeLeaves.Add(new LeafElement()
                                            {
                                                text = GetGroupDisplayName(tagCopy),
                                                onClick = p =>
                                                {
                                                    foreach (Interpolable interp in currentlySelectedInterpolables)
                                                    {
                                                        if (interp.RemoveTag(tagCopy))
                                                            LoopLog("Remove tag \"" + tagCopy + "\" from " + (string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias));
                                                    }
                                                    UpdateInterpolablesView();
                                                }
                                            });
                                        }
                                        if (removeLeaves.Count > 0)
                                        {
                                            elements.Add(new GroupElement()
                                            {
                                                icon = _checkboxCompositeSprite,
                                                text = "Remove Tag",
                                                elements = removeLeaves
                                            });
                                        }
                                    }

                                    elements.Add(new LeafElement()
                                    {
                                        icon = _checkboxSprite,
                                        text = "Clear Tags",
                                        onClick = p =>
                                        {
                                            foreach (Interpolable interp in currentlySelectedInterpolables)
                                            {
                                                if (interp.IsLoopConfigTrack())
                                                    continue;
                                                interp.ClearTags();
                                                LoopLog("Cleared tags on " + (string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias));
                                            }
                                            UpdateInterpolablesView();
                                        }
                                    });

                                    // Select all business tracks that have a given tag
                                    {
                                        var selectLeaves = new List<AContextMenuElement>();
                                        foreach (string t in CollectAllTrackTags())
                                        {
                                            string tagCopy = t;
                                            selectLeaves.Add(new LeafElement()
                                            {
                                                text = GetGroupDisplayName(tagCopy),
                                                onClick = p =>
                                                {
                                                    var matches = new List<Interpolable>();
                                                    foreach (Interpolable interp in _interpolables.Values)
                                                    {
                                                        if (interp.IsLoopConfigTrack())
                                                            continue;
                                                        if (interp.HasTag(tagCopy))
                                                            matches.Add(interp);
                                                    }
                                                    if (matches.Count == 0)
                                                    {
                                                        LoopLog("Select by tag [" + tagCopy + "]: no tracks found.");
                                                        return;
                                                    }
                                                    SelectInterpolable(matches.ToArray());
                                                    LoopLog("Selected " + matches.Count + " track(s) with tag [" + tagCopy + "].");
                                                }
                                            });
                                        }
                                        if (selectLeaves.Count > 0)
                                        {
                                            elements.Add(new GroupElement()
                                            {
                                                icon = _checkboxCompositeSprite,
                                                text = "Select Tracks With Tag",
                                                elements = selectLeaves
                                            });
                                        }
                                    }

                                    // Bake loop → real keyframes
                                    {
                                        var bakeLeaves = new List<AContextMenuElement>();
                                        foreach (string t in CollectAllTrackTags())
                                        {
                                            string tagCopy = t;
                                            bakeLeaves.Add(new LeafElement()
                                            {
                                                text = GetGroupDisplayName(tagCopy),
                                                onClick = p =>
                                                {
                                                    BakeLoopTag(tagCopy);
                                                }
                                            });
                                        }
                                        if (bakeLeaves.Count > 0)
                                        {
                                            elements.Add(new GroupElement()
                                            {
                                                icon = _checkboxCompositeSprite,
                                                text = "Bake Loop To Keyframes",
                                                elements = bakeLeaves
                                            });
                                        }
                                        else
                                        {
                                            elements.Add(new LeafElement()
                                            {
                                                text = "Bake Loop (no tags yet)",
                                                onClick = p => LoopLog("UI: Bake Loop — no tags on business tracks. Edit Tags first.")
                                            });
                                        }
                                    }
                                }

                                elements.Add(new LeafElement()
                                {
                                    icon = _deleteSprite,
                                    text = "Delete",
                                    onClick = p =>
                                    {
                                        string message = currentlySelectedInterpolables.Count > 1
                                                ? "Are you sure you want to delete these Interpolables?"
                                                : "Are you sure you want to delete this Interpolable?";
                                        UIUtility.DisplayConfirmationDialog(result =>
                                        {
                                            if (result)
                                                RemoveInterpolables(currentlySelectedInterpolables);
                                        }, message);
                                    }
                                });
                                ThmLocalizeContextMenuElements(elements);
                                UIUtility.ShowContextMenu(_ui, localPoint, elements, 220);
                            }
                            break;
                    }
                };
                _displayedInterpolables.Add(display);
            }
            display.gameObject.SetActive(true);
            return display;
        }

        private InterpolableModelDisplay GetInterpolableModelDisplay(int i)
        {
            InterpolableModelDisplay display;
            if (i < _displayedInterpolableModels.Count)
                display = _displayedInterpolableModels[i];
            else
            {
                display = new InterpolableModelDisplay();
                display.gameObject = GameObject.Instantiate(_interpolableModelPrefab);
                display.gameObject.hideFlags = HideFlags.None;
                display.layoutElement = display.gameObject.GetComponent<LayoutElement>();
                display.name = display.gameObject.transform.Find("Label").GetComponent<Text>();
                // “可用插值模型”行：暗凹槽底 + 次要文字，和已上时间轴的真实轨道区分开
                ThmStyleModelRow(display.gameObject.transform, display.name);

                display.gameObject.transform.SetParent(_verticalScrollView.content);
                display.gameObject.transform.localPosition = Vector3.zero;
                display.gameObject.transform.localScale = Vector3.one;
                _displayedInterpolableModels.Add(display);
            }
            display.gameObject.SetActive(true);
            return display;
        }

        private HeaderDisplay GetHeaderDisplay(int i, bool treeHeader = false)
        {
            HeaderDisplay display;
            if (i < _displayedOwnerHeader.Count)
                display = _displayedOwnerHeader[i];
            else
            {
                display = new HeaderDisplay();
                display.gameObject = GameObject.Instantiate(_headerPrefab);
                display.gameObject.hideFlags = HideFlags.None;
                display.layoutElement = display.gameObject.GetComponent<LayoutElement>();
                display.container = (RectTransform)display.gameObject.transform.Find("Container");
                display.name = display.container.Find("Text").GetComponent<Text>();
                display.inputField = display.container.Find("InputField").GetComponent<InputField>();
                // 模型分区的组头（treeHeader=false）：用暗底 + 次要文字，和真实分组区分开
                if (treeHeader == false)
                    ThmStyleModelSectionHeader(display.container, display.name);

                display.gameObject.transform.SetParent(_verticalScrollView.content);
                display.gameObject.transform.localPosition = Vector3.zero;
                display.gameObject.transform.localScale = Vector3.one;
                display.inputField.gameObject.SetActive(false);

                display.container.gameObject.AddComponent<PointerDownHandler>().onPointerDown = (e) =>
                {
                    switch (e.button)
                    {
                        case PointerEventData.InputButton.Left:
                            if (display.group != null)
                                display.group.obj.expanded = !display.group.obj.expanded;
                            else
                                display.expanded = !display.expanded;
                            UpdateInterpolablesView();
                            break;
                        case PointerEventData.InputButton.Middle:
                            if (display.group != null && Input.GetKey(KeyCode.LeftControl))
                            {
                                List<Interpolable> interpolables = new List<Interpolable>();
                                _interpolablesTree.Recurse(display.group, (n, d) =>
                                {
                                    if (n.type == INodeType.Leaf)
                                        interpolables.Add(((LeafNode<Interpolable>)n).obj);
                                });

                                RemoveInterpolables(interpolables);
                                _interpolablesTree.Remove(display.group);
                            }
                            break;
                        case PointerEventData.InputButton.Right:
                            if (display.group != null && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)_ui.transform, e.position, e.pressEventCamera, out Vector2 localPoint))
                            {
                                if (_selectedInterpolables.Count != 0)
                                    ClearSelectedInterpolables();

                                List<AContextMenuElement> elements = new List<AContextMenuElement>();

                                elements.Add(new LeafElement()
                                {
                                    icon = _renameSprite,
                                    text = "Rename",
                                    onClick = p =>
                                    {
                                        display.inputField.gameObject.SetActive(true);
                                        display.inputField.onEndEdit = new InputField.SubmitEvent();
                                        display.inputField.text = display.@group.obj.name;
                                        display.inputField.onEndEdit.AddListener(s =>
                                        {
                                            string newName = display.inputField.text.Trim();
                                            if (newName.Length != 0)
                                                display.group.obj.name = newName;
                                            display.inputField.gameObject.SetActive(false);
                                            UpdateInterpolablesView();
                                        });
                                        display.inputField.ActivateInputField();
                                        display.inputField.Select();
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _selectAllSprite,
                                    text = "Select Interpolables under",
                                    onClick = p =>
                                    {
                                        List<Interpolable> toSelect = new List<Interpolable>();
                                        _interpolablesTree.Recurse(display.group, (n, d) =>
                                        {
                                            if (n.type == INodeType.Leaf)
                                                toSelect.Add(((LeafNode<Interpolable>)n).obj);
                                        });
                                        SelectInterpolable(toSelect.ToArray());
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _selectAllSprite,
                                    text = "Select keyframes",
                                    onClick = p =>
                                    {
                                        List<KeyValuePair<float, Keyframe>> toSelect = new List<KeyValuePair<float, Keyframe>>();
                                        _interpolablesTree.Recurse(display.group, (n, d) =>
                                        {
                                            if (n.type == INodeType.Leaf)
                                                toSelect.AddRange(((LeafNode<Interpolable>)n).obj.keyframes);
                                        });
                                        SelectKeyframes(toSelect);
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _selectAllSprite,
                                    text = "Select keyframes before cursor",
                                    onClick = p =>
                                    {
                                        List<KeyValuePair<float, Keyframe>> toSelect = new List<KeyValuePair<float, Keyframe>>();
                                        float currentTime = _playbackTime % _duration;
                                        _interpolablesTree.Recurse(display.group, (n, d) =>
                                        {
                                            if (n.type == INodeType.Leaf)
                                                toSelect.AddRange(((LeafNode<Interpolable>)n).obj.keyframes.Where(k => k.Key < currentTime));
                                        });
                                        SelectKeyframes(toSelect);
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _selectAllSprite,
                                    text = "Select keyframes after cursor",
                                    onClick = p =>
                                    {
                                        List<KeyValuePair<float, Keyframe>> toSelect = new List<KeyValuePair<float, Keyframe>>();
                                        float currentTime = _playbackTime % _duration;
                                        _interpolablesTree.Recurse(display.group, (n, d) =>
                                        {
                                            if (n.type == INodeType.Leaf)
                                                toSelect.AddRange(((LeafNode<Interpolable>)n).obj.keyframes.Where(k => k.Key >= currentTime));
                                        });
                                        SelectKeyframes(toSelect);
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _addSprite,
                                    text = "Add keyframes at cursor",
                                    onClick = p =>
                                    {
                                        float time = _playbackTime % _duration;
                                        List<Interpolable> leaves = new List<Interpolable>();
                                        _interpolablesTree.Recurse(display.group, (n, d) =>
                                        {
                                            if (n.type == INodeType.Leaf)
                                                leaves.Add(((LeafNode<Interpolable>)n).obj);
                                        });
                                        KfUndoBatchBegin(leaves);
                                        foreach (Interpolable leaf in leaves)
                                            TryAddKeyframe(leaf, time);
                                        KfUndoBatchEnd("Add keyframes");
                                        UpdateGrid();
                                    }
                                });
                                // Group bulk tags
                                if (display.group != null)
                                {
                                    elements.Add(new LeafElement()
                                    {
                                        icon = _renameSprite,
                                        text = "Add Tag to Group...",
                                        onClick = p =>
                                        {
                                            display.inputField.gameObject.SetActive(true);
                                            display.inputField.onEndEdit = new InputField.SubmitEvent();
                                            display.inputField.text = "";
                                            display.inputField.onEndEdit.AddListener(s =>
                                            {
                                                int count = 0;
                                                _interpolablesTree.Recurse(display.group, (n, d) =>
                                                {
                                                    if (n.type != INodeType.Leaf)
                                                        return;
                                                    Interpolable interp = ((LeafNode<Interpolable>)n).obj;
                                                    if (interp.IsLoopConfigTrack())
                                                        return;
                                                    if (interp.AddTag(s))
                                                    {
                                                        NormalizeLoopTagAliases(interp);
                                                        count++;
                                                    }
                                                });
                                                LoopLog("Group add tag [" + Interpolable.NormalizeTag(s) + "] applied to " + count + " track(s)");
                                                display.inputField.gameObject.SetActive(false);
                                                UpdateInterpolablesView();
                                            });
                                            display.inputField.ActivateInputField();
                                            display.inputField.Select();
                                        }
                                    });
                                    elements.Add(new LeafElement()
                                    {
                                        icon = _checkboxSprite,
                                        text = "Clear Tags in Group",
                                        onClick = p =>
                                        {
                                            int count = 0;
                                            _interpolablesTree.Recurse(display.group, (n, d) =>
                                            {
                                                if (n.type != INodeType.Leaf)
                                                    return;
                                                Interpolable interp = ((LeafNode<Interpolable>)n).obj;
                                                if (interp.IsLoopConfigTrack())
                                                    return;
                                                if (interp.tags.Count > 0)
                                                {
                                                    interp.ClearTags();
                                                    count++;
                                                }
                                            });
                                            LoopLog("Group cleared tags on " + count + " track(s)");
                                            UpdateInterpolablesView();
                                        }
                                    });
                                }
                                var treeGroups = GetInterpolablesTreeGroups(new List<INode> { display.group });
                                if (treeGroups.Count > 0)
                                {
                                    elements.Add(new GroupElement()
                                    {
                                        icon = _addToFolderSprite,
                                        text = "Parent to",
                                        elements = treeGroups
                                    });
                                }
                                elements.Add(new LeafElement()
                                {
                                    icon = _checkboxSprite,
                                    text = "Disable",
                                    onClick = p =>
                                    {
                                        _interpolablesTree.Recurse(display.group, (n, d) =>
                                        {
                                            if (n.type == INodeType.Leaf)
                                                ((LeafNode<Interpolable>)n).obj.enabled = false;
                                        });
                                        UpdateInterpolablesView();
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _checkboxCompositeSprite,
                                    text = "Enable",
                                    onClick = p =>
                                    {
                                        _interpolablesTree.Recurse(display.group, (n, d) =>
                                        {
                                            if (n.type == INodeType.Leaf)
                                                ((LeafNode<Interpolable>)n).obj.enabled = true;
                                        });
                                        UpdateInterpolablesView();
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _chevronUpSprite,
                                    text = "Move up",
                                    onClick = p =>
                                    {
                                        _interpolablesTree.MoveUp(display.group);
                                        UpdateInterpolablesView();
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _chevronDownSprite,
                                    text = "Move down",
                                    onClick = p =>
                                    {
                                        _interpolablesTree.MoveDown(display.group);
                                        UpdateInterpolablesView();
                                    }
                                });
                                elements.Add(new LeafElement()
                                {
                                    icon = _deleteSprite,
                                    text = "Delete",
                                    onClick = p =>
                                    {
                                        UIUtility.DisplayConfirmationDialog(result =>
                                        {
                                            if (result)
                                            {
                                                List<Interpolable> interpolables = new List<Interpolable>();
                                                _interpolablesTree.Recurse(display.group, (n, d) =>
                                                {
                                                    if (n.type == INodeType.Leaf)
                                                        interpolables.Add(((LeafNode<Interpolable>)n).obj);
                                                });

                                                _interpolablesTree.Remove(display.group);
                                                RemoveInterpolables(interpolables);
                                            }
                                        }, "Are you sure you want to delete this group?");
                                    }
                                });
                                ThmLocalizeContextMenuElements(elements);
                                UIUtility.ShowContextMenu(_ui, localPoint, elements, 180);
                            }
                            break;
                    }
                };

                _displayedOwnerHeader.Add(display);
            }
            display.gameObject.SetActive(true);
            display.layoutElement.preferredHeight = treeHeader ? Math.Max(interpolableHeight * 2f / 3f, _interpolableMinHeight) : interpolableHeight;
            return display;
        }

        private List<AContextMenuElement> GetInterpolablesTreeGroups(ICollection<INode> toParent)
        {
            var groupsToIgnore = new List<IGroupNode>();

            // Ensure that groups can't be parented to a group that they are a parent of
            var groupNodes = toParent.OfType<IGroupNode>().ToList();
            var hasGroups = groupNodes.Count > 0;
            if (hasGroups)
                groupsToIgnore.AddRange(groupNodes.Map(node => node.children.OfType<IGroupNode>()));

            // If all items have the same parent, remove it from the options
            var parents = toParent.Select(n => n.parent).Distinct().ToList();
            if (parents.Count == 1 && parents[0] != null)
            {
                groupsToIgnore.Add(parents[0]);
            }

            var possibleParents = RecurseInterpolablesTreeGroups(_interpolablesTree.tree, toParent, groupsToIgnore, hasGroups);

            if (parents.Count != 1 || parents[0] != null)
            {
                possibleParents.Insert(0, new LeafElement()
                {
                    text = "Nothing",
                    onClick = p =>
                    {
                        _interpolablesTree.ParentTo(toParent, null);
                        UpdateInterpolablesView();
                    }
                });
            }

            return possibleParents;
        }

        private List<AContextMenuElement> RecurseInterpolablesTreeGroups(List<INode> nodes, ICollection<INode> toParent, ICollection<IGroupNode> toIgnore, bool ignoreChildren)
        {
            var elements = new List<AContextMenuElement>();

            foreach (var group in nodes.OfType<GroupNode<InterpolableGroup>>())
            {
                var ignored = toIgnore.Contains(group);
                if (!ignored)
                {
                    elements.Add(new LeafElement()
                    {
                        icon = _addToFolderSprite,
                        text = group.obj.name,
                        onClick = p =>
                        {
                            _interpolablesTree.ParentTo(toParent, group);
                            UpdateInterpolablesView();
                        }
                    });
                }
                if (!ignored || !ignoreChildren)
                {
                    var subElements = RecurseInterpolablesTreeGroups(group.children, toParent, toIgnore, ignoreChildren);
                    if (subElements.Count > 0)
                    {
                        elements.Add(new GroupElement()
                        {
                            text = group.obj.name,
                            elements = subElements
                        });
                    }
                }
            }
            return elements;
        }

        private void HighlightInterpolable(Interpolable interpolable, bool scrollTo = true)
        {
            InterpolableDisplay display = _displayedInterpolables.FirstOrDefault(d => d.interpolable.obj == interpolable);
            if (display == null)
                return;

            if (scrollTo)
            {
                var rectTransform = (RectTransform)display.container.parent;                
                var parent = (RectTransform)rectTransform.parent;
                var view = (RectTransform)parent.parent;

                float scrollY = -rectTransform.anchoredPosition.y - view.rect.height * 0.5f;
                scrollY = Mathf.Clamp(scrollY, 0, parent.rect.height - view.rect.height * 0.5f);

                var position = parent.anchoredPosition;
                position.y = scrollY;
                parent.anchoredPosition = position;
            }

            StartCoroutine(HighlightInterpolable_Routine(display, interpolable));
        }

        private IEnumerator HighlightInterpolable_Routine(InterpolableDisplay display, Interpolable interpolable)
        {
            if (display != null)
            {
                float startTime = Time.unscaledTime;
                while (Time.unscaledTime - startTime < 0.25f)
                {
                    ThmTrackFlash(display, interpolable.color, Mathf.Clamp01((Time.unscaledTime - startTime) * 4f));
                    yield return null;
                }
                startTime = Time.unscaledTime;
                while (Time.unscaledTime - startTime < 1f)
                {
                    ThmTrackFlash(display, interpolable.color, (Mathf.Cos((Time.unscaledTime - startTime) * Mathf.PI * 4f) + 1f) / 2f);
                    yield return null;
                }
                startTime = Time.unscaledTime;
                while (Time.unscaledTime - startTime < 0.25f)
                {
                    ThmTrackFlash(display, interpolable.color, 1f - Mathf.Clamp01((Time.unscaledTime - startTime) * 4f));
                    yield return null;
                }
                UpdateInterpolableColor(display, interpolable.color);
            }
        }

        private void PotentiallyBeginAreaSelect(PointerEventData e)
        {
            Vector2 localPoint;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_keyframesContainer, e.position, e.pressEventCamera, out localPoint))
            {
                if (Input.GetKey(KeyCode.LeftShift))
                {
                    float time = 10f * localPoint.x / (_baseGridWidth * _zoomLevel);
                    float beat = _blockLength / _divisions;
                    float mod = time % beat;
                    if (mod / beat > 0.5f)
                        time += beat - mod;
                    else
                        time -= mod;
                    localPoint.x = time * (_baseGridWidth * _zoomLevel) / 10f;
                }
                _areaSelectFirstPoint = localPoint;
            }
            _isAreaSelecting = false;
        }

        private void BeginAreaSelect(PointerEventData e)
        {
            _isAreaSelecting = true;
            _selectionArea.gameObject.SetActive(true);
        }

        private void UpdateAreaSelect(PointerEventData e)
        {
            if (_isAreaSelecting == false)
                return;
            Vector2 localPoint;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_keyframesContainer, e.position, e.pressEventCamera, out localPoint))
            {
                if (Input.GetKey(KeyCode.LeftShift))
                {
                    float time = 10f * localPoint.x / (_baseGridWidth * _zoomLevel);
                    float beat = _blockLength / _divisions;
                    float mod = time % beat;
                    if (mod / beat > 0.5f)
                        time += beat - mod;
                    else
                        time -= mod;
                    localPoint.x = time * (_baseGridWidth * _zoomLevel) / 10f;
                }
                Vector2 min = new Vector2(Mathf.Min(_areaSelectFirstPoint.x, localPoint.x), Mathf.Min(_areaSelectFirstPoint.y, localPoint.y));
                Vector2 max = new Vector2(Mathf.Max(_areaSelectFirstPoint.x, localPoint.x), Mathf.Max(_areaSelectFirstPoint.y, localPoint.y));

                if( Input.GetKey(KeyCode.LeftAlt) )
                {
                    //Maximize the top and bottom of the selection
                    var rect = _keyframesContainer.rect;
                    min.y = rect.yMin;
                    max.y = rect.yMax;
                }

                _selectionArea.offsetMin = min;
                _selectionArea.offsetMax = max;
            }
        }

        private void EndAreaSelect(PointerEventData e)
        {
            Vector2 localPoint;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_keyframesContainer, e.position, e.pressEventCamera, out localPoint))
                return;
            float firstTime = 10f * _areaSelectFirstPoint.x / (_baseGridWidth * _zoomLevel);
            float secondTime = 10f * localPoint.x / (_baseGridWidth * _zoomLevel);
            if (Input.GetKey(KeyCode.LeftShift))
            {
                float beat = _blockLength / _divisions;
                float mod = secondTime % beat;
                if (mod / beat > 0.5f)
                    secondTime += beat - mod;
                else
                    secondTime -= mod;
            }
            if (secondTime < firstTime)
            {
                float temp = firstTime;
                firstTime = secondTime;
                secondTime = temp;
            }
            float minY = Mathf.Min(_areaSelectFirstPoint.y, localPoint.y);
            float maxY = Mathf.Max(_areaSelectFirstPoint.y, localPoint.y);

            if (Input.GetKey(KeyCode.LeftAlt) )
            {
                //Maximize the top and bottom of the selection
                var rect = _keyframesContainer.rect;
                minY = rect.yMin;
                maxY = rect.yMax;
            }

            _selectionArea.gameObject.SetActive(false);
            _isAreaSelecting = false;

            List<KeyValuePair<float, Keyframe>> toSelect = new List<KeyValuePair<float, Keyframe>>();
            foreach (InterpolableDisplay display in _displayedInterpolables)
            {
                if (display.gameObject.activeSelf == false)
                    break;
                float height = ((RectTransform)display.gameObject.transform).anchoredPosition.y;

                if (height > minY && height < maxY)
                {
                    foreach (KeyValuePair<float, Keyframe> pair in display.interpolable.obj.keyframes)
                    {
                        if (pair.Key >= firstTime && pair.Key <= secondTime)
                            toSelect.Add(pair);
                    }

                }
            }
            if (Input.GetKey(KeyCode.LeftControl))
                SelectAddKeyframes(toSelect);
            else
                SelectKeyframes(toSelect);
        }

        private void SelectAddInterpolable(params Interpolable[] interpolables)
        {
            foreach (Interpolable interpolable in interpolables)
            {
                int index = _selectedInterpolables.FindIndex(k => k == interpolable);
                if (index != -1)
                    _selectedInterpolables.RemoveAt(index);
                else
                    _selectedInterpolables.Add(interpolable);
            }
            UpdateInterpolableSelection();
        }

        private void SelectInterpolable(params Interpolable[] interpolables)
        {
            _selectedInterpolables.Clear();
            SelectAddInterpolable(interpolables);
        }

        private void ClearSelectedInterpolables()
        {
            _selectedInterpolables.Clear();
            UpdateInterpolableSelection();
        }

        private void UpdateInterpolableSelection()
        {
            foreach (InterpolableDisplay display in _displayedInterpolables)
            {
                bool selected = _selectedInterpolables.Any(e => e == display.interpolable.obj);
                display.selectedOutline.gameObject.SetActive(selected);
                // 选中不再用棋盘底(Checkers)标记，整条轨道的底色变化在 ThmApplyTrackColor 里按选中态给
                display.background.material.SetFloat("_DrawChecker", 0f);
                display.gridBackground.material.SetFloat("_DrawChecker", 0f);
                display.name.fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
                ThmApplyTrackColor(display, display.interpolable.obj.color);
                // Forcing the texture to refresh
                display.background.enabled = false;
                display.background.enabled = true;
                display.gridBackground.enabled = false;
                display.gridBackground.enabled = true;
            }
        }

        private void UpdateGrid()
        {
            DrawLoopRegionOverlays();

            _durationInputField.text = $"{Mathf.FloorToInt(_duration / 60):00}:{(_duration % 60):00.00}";

            _horizontalScrollView.content.sizeDelta = new Vector2(_baseGridWidth * _zoomLevel * _duration / 10f, _horizontalScrollView.content.sizeDelta.y);
            UpdateGridMaterial();
            int max = Mathf.CeilToInt(_duration / _blockLength);
            int textIndex = 0;
            for (int i = 1; i < max; i++)
            {
                float xPos = i * _blockLength * _baseGridWidth * _zoomLevel / 10;
                Text t;
                if (textIndex < _timeTexts.Count)
                    t = _timeTexts[textIndex];
                else
                {
                    t = UIUtility.CreateText("Time " + textIndex, _textsContainer);
                    t.alignByGeometry = true;
                    t.alignment = TextAnchor.MiddleLeft;
                    t.color = UiTextSub;
                    t.fontSize = 10;
                    t.raycastTarget = false;
                    t.rectTransform.SetRect(Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(60f, 0f));
                    _timeTexts.Add(t);
                }
                t.text = $"{Mathf.FloorToInt((i * _blockLength) / 60):00}:{((i * _blockLength) % 60):00.##}";
                t.gameObject.SetActive(true);
                t.rectTransform.anchoredPosition = new Vector2(xPos + 4f, t.rectTransform.anchoredPosition.y);

                // 时间刻度线（灰色 1px 竖线）
                Image tick;
                if (textIndex < _timeTicks.Count)
                    tick = _timeTicks[textIndex];
                else
                {
                    GameObject tickGo = new GameObject("Time Tick " + textIndex, typeof(RectTransform));
                    tickGo.transform.SetParent(_textsContainer, false);
                    tick = tickGo.AddComponent<Image>();
                    tick.sprite = ThmSolidSprite();
                    tick.type = Image.Type.Simple;
                    tick.color = ThmTickColor;
                    tick.raycastTarget = false;
                    RectTransform trt = (RectTransform)tickGo.transform;
                    trt.anchorMin = new Vector2(0f, 0f);
                    trt.anchorMax = new Vector2(0f, 1f);
                    trt.pivot = new Vector2(0f, 0.5f);
                    trt.sizeDelta = new Vector2(1f, 0f);
                    tickGo.transform.SetAsFirstSibling();
                    _timeTicks.Add(tick);
                }
                tick.gameObject.SetActive(true);
                ((RectTransform)tick.transform).anchoredPosition = new Vector2(xPos, 0f);

                // 贯穿轨道区的亮色时间刻度竖线（底层网格线太暗，这里补一条亮的）
                Image gridTick;
                if (textIndex < _gridTicks.Count)
                    gridTick = _gridTicks[textIndex];
                else
                {
                    Transform lineHost = _keyframesContainer != null ? (Transform)_keyframesContainer : _miscContainer;
                    GameObject gtGo = new GameObject("Grid Tick " + textIndex, typeof(RectTransform));
                    gtGo.transform.SetParent(lineHost, false);
                    gridTick = gtGo.AddComponent<Image>();
                    gridTick.sprite = ThmSolidSprite();
                    gridTick.type = Image.Type.Simple;
                    gridTick.color = ThmGridTickColor;
                    gridTick.raycastTarget = false;
                    RectTransform grt = (RectTransform)gtGo.transform;
                    grt.anchorMin = new Vector2(0f, 0f);
                    grt.anchorMax = new Vector2(0f, 1f);
                    grt.pivot = new Vector2(0f, 0.5f);
                    grt.sizeDelta = new Vector2(1f, 0f);
                    gtGo.transform.SetAsFirstSibling();
                    _gridTicks.Add(gridTick);
                }
                gridTick.gameObject.SetActive(true);
                ((RectTransform)gridTick.transform).anchoredPosition = new Vector2(xPos, 0f);
                ++textIndex;
            }
            for (; textIndex < _timeTexts.Count; textIndex++)
                _timeTexts[textIndex].gameObject.SetActive(false);
            for (int tickIndex = textIndex; tickIndex < _timeTicks.Count; tickIndex++)
                _timeTicks[tickIndex].gameObject.SetActive(false);
            for (int gtIndex = textIndex; gtIndex < _gridTicks.Count; gtIndex++)
                _gridTicks[gtIndex].gameObject.SetActive(false);


            bool showAll = _allToggle.isOn;
            int keyframeIndex = 0;
            int interpolableIndex = 0;
            UpdateKeyframesTree(_interpolablesTree.tree, showAll, ref interpolableIndex, ref keyframeIndex);

            for (; keyframeIndex < _displayedKeyframes.Count; ++keyframeIndex)
            {
                KeyframeDisplay display = _displayedKeyframes[keyframeIndex];
                display.gameObject.SetActive(false);
                display.keyframe = null;
            }

            UpdateKeyframeSelection();

            UpdateCursor();

            this.ExecuteDelayed2(() => _keyframesContainer.sizeDelta = new Vector2(_keyframesContainer.sizeDelta.x, _verticalScrollView.content.rect.height), 2);
        }

        private void UpdateKeyframesTree(List<INode> nodes, bool showAll, ref int interpolableIndex, ref int keyframeIndex)
        {
            foreach (INode node in nodes)
            {
                switch (node.type)
                {
                    case INodeType.Leaf:
                        Interpolable interpolable = ((LeafNode<Interpolable>)node).obj;
                        if (showAll == false && ((interpolable.oci != null && interpolable.oci != _selectedOCI) || !interpolable.ShouldShow()))
                            continue;

                        if (!IsFilterInterpolationMatch(interpolable))
                            continue;

                        InterpolableDisplay interpolableDisplay = _displayedInterpolables[interpolableIndex];

                        foreach (KeyValuePair<float, Keyframe> keyframePair in interpolable.keyframes)
                        {
                            KeyframeDisplay display;
                            if (keyframeIndex < _displayedKeyframes.Count)
                                display = _displayedKeyframes[keyframeIndex];
                            else
                            {
                                display = new KeyframeDisplay();
                                display.gameObject = GameObject.Instantiate(_keyframePrefab);
                                display.gameObject.hideFlags = HideFlags.None;
                                display.image = display.gameObject.transform.Find("RawImage").GetComponent<RawImage>();

                                display.gameObject.transform.SetParent(_keyframesContainer);
                                display.gameObject.transform.localPosition = Vector3.zero;
                                display.gameObject.transform.localScale = Vector3.one;

                                // Hover tooltip on track keyframes is intentionally not attached.
                                // The shared tooltip panel is positioned exactly at the mouse cursor and keeps
                                // raycastTarget enabled, and keyframe displays are pooled/deactivated while hovered
                                // (OnPointerExit may never fire on older Unity), which left it stuck on screen and
                                // swallowing pointer events. Keyframe time/value is already shown in the Keyframe Window.
                                PointerDownHandler pointerDown = display.gameObject.AddComponent<PointerDownHandler>();
                                pointerDown.onPointerDown = (e) =>
                                {
                                    if (Input.GetKey(KeyCode.LeftAlt))
                                        return;
                                    switch (e.button)
                                    {
                                        case PointerEventData.InputButton.Left:
                                            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                                                SelectAddKeyframes(display.keyframe.parent.keyframes.First(k => k.Value == display.keyframe));
                                            else if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                                            {
                                                KeyValuePair<float, Keyframe> lastSelected = _selectedKeyframes.LastOrDefault(k => k.Value.parent == display.keyframe.parent);
                                                if (lastSelected.Value != null)
                                                {
                                                    KeyValuePair<float, Keyframe> selectingNow = display.keyframe.parent.keyframes.First(k => k.Value == display.keyframe);
                                                    float minTime;
                                                    float maxTime;
                                                    if (lastSelected.Key < selectingNow.Key)
                                                    {
                                                        minTime = lastSelected.Key;
                                                        maxTime = selectingNow.Key;
                                                    }
                                                    else
                                                    {
                                                        minTime = selectingNow.Key;
                                                        maxTime = lastSelected.Key;
                                                    }
                                                    SelectAddKeyframes(display.keyframe.parent.keyframes.Where(k => k.Key > minTime && k.Key < maxTime));
                                                    SelectAddKeyframes(selectingNow);
                                                }
                                                else
                                                    SelectAddKeyframes(display.keyframe.parent.keyframes.First(k => k.Value == display.keyframe));
                                            }
                                            else
                                                SelectKeyframes(display.keyframe.parent.keyframes.First(k => k.Value == display.keyframe));

                                            break;
                                        case PointerEventData.InputButton.Right:
                                            {
                                                KeyValuePair<float, Keyframe> kPair = display.keyframe.parent.keyframes.First(k => k.Value == display.keyframe);
                                                SeekPlaybackTime(kPair.Key);
                                                if (_selectedKeyframes.Count == 0 || _selectedKeyframes.Any(k => k.Value == display.keyframe) == false)
                                                    SelectKeyframes(kPair);
                                                // Tag is chosen in the Keyframe Window (not a context menu)
                                            }
                                            break;
                                        case PointerEventData.InputButton.Middle:
                                            if (Input.GetKey(KeyCode.LeftControl))
                                            {
                                                List<KeyValuePair<float, Keyframe>> toDelete = new List<KeyValuePair<float, Keyframe>>();
                                                if (Input.GetKey(KeyCode.LeftShift))
                                                    toDelete.AddRange(_selectedKeyframes);
                                                KeyValuePair<float, Keyframe> kPair = display.keyframe.parent.keyframes.FirstOrDefault(k => k.Value == display.keyframe);
                                                if (kPair.Value != null)
                                                    toDelete.Add(kPair);
                                                if (toDelete.Count != 0)
                                                {
                                                    DeleteKeyframes(toDelete);
                                                    _tooltip.transform.parent.gameObject.SetActive(false);
                                                }
                                            }
                                            break;
                                    }
                                };

                                DragHandler dragHandler = display.gameObject.AddComponent<DragHandler>();
                                dragHandler.onBeginDrag = e =>
                                {
                                    if (Input.GetKey(KeyCode.LeftAlt) == false)
                                        return;
                                    Vector2 localPoint;
                                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_keyframesContainer, e.position, e.pressEventCamera, out localPoint))
                                    {
                                        _selectedKeyframesXOffset.Clear();
                                        foreach (KeyValuePair<float, Keyframe> selectedKeyframe in _selectedKeyframes)
                                        {
                                            KeyframeDisplay selectedDisplay = _displayedKeyframes.Find(d => d.keyframe == selectedKeyframe.Value);
                                            _selectedKeyframesXOffset.Add(selectedDisplay, ((RectTransform)selectedDisplay.gameObject.transform).anchoredPosition.x - localPoint.x);
                                        }
                                    }
                                    if (_selectedKeyframesXOffset.Count != 0)
                                        isPlaying = false;
                                    e.Reset();
                                };
                                dragHandler.onDrag = e =>
                                {
                                    if (_selectedKeyframesXOffset.Count == 0)
                                        return;
                                    Vector2 localPoint;
                                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_keyframesContainer, e.position, e.pressEventCamera, out localPoint))
                                    {
                                        float x = localPoint.x;
                                        foreach (KeyValuePair<KeyframeDisplay, float> pair in _selectedKeyframesXOffset)
                                        {
                                            float localX = localPoint.x + pair.Value;
                                            if (localX < 0f)
                                                x = localPoint.x - localX;
                                        }

                                        if (Input.GetKey(KeyCode.LeftShift))
                                        {
                                            float time = 10f * x / (_baseGridWidth * _zoomLevel);
                                            float beat = _blockLength / _divisions;
                                            float mod = time % beat;
                                            if (mod / beat > 0.5f)
                                                time += beat - mod;
                                            else
                                                time -= mod;
                                            x = (time * _baseGridWidth * _zoomLevel) / 10f - _selectedKeyframesXOffset[display];
                                        }

                                        foreach (KeyValuePair<KeyframeDisplay, float> pair in _selectedKeyframesXOffset)
                                        {
                                            RectTransform rt = ((RectTransform)pair.Key.gameObject.transform);
                                            rt.anchoredPosition = new Vector2(x + pair.Value, rt.anchoredPosition.y);
                                        }
                                    }
                                    e.Reset();
                                };

                                dragHandler.onEndDrag = e =>
                                {
                                    if (_selectedKeyframesXOffset.Count == 0)
                                        return;

                                    Dictionary<Keyframe, float> moves = new Dictionary<Keyframe, float>();
                                    foreach (KeyValuePair<KeyframeDisplay, float> pair in _selectedKeyframesXOffset)
                                    {
                                        RectTransform rt = ((RectTransform)pair.Key.gameObject.transform);
                                        moves[pair.Key.keyframe] = 10f * rt.anchoredPosition.x / (_baseGridWidth * _zoomLevel);
                                    }

                                    int blocked = 0;
                                    foreach (KeyValuePair<Keyframe, float> move in moves)
                                    {
                                        Keyframe occupant = FindOccupant(move.Key.parent, move.Value, move.Key);
                                        if (occupant != null && !moves.ContainsKey(occupant))
                                            ++blocked;
                                    }

                                    if (blocked > 0)
                                    {
                                        Logger.LogMessage("Move blocked: " + blocked + " keyframe(s) would overlap existing keyframes");
                                    }
                                    else
                                    {
                                        List<KeyValuePair<Keyframe, float>> ordered = new List<KeyValuePair<Keyframe, float>>(moves);
                                        Keyframe reference = ordered[0].Key;
                                        float referenceOldTime = reference.parent.keyframes.Keys[reference.parent.keyframes.IndexOfValue(reference)];
                                        bool forward = ordered[0].Value >= referenceOldTime;
                                        ordered.Sort((a, b) => forward ? b.Value.CompareTo(a.Value) : a.Value.CompareTo(b.Value));

                                        KfUndoBatchBegin(ordered.Select(m => m.Key.parent));
                                        foreach (KeyValuePair<Keyframe, float> move in ordered)
                                        {
                                            if (!TryMoveKeyframe(move.Key, move.Value))
                                            {
                                                Logger.LogError("Move to " + move.Value + " failed despite passing the collision precheck");
                                            }
                                        }
                                        KfUndoBatchEnd("Move keyframes");
                                    }

                                    e.Reset();
                                    _selectedKeyframesXOffset.Clear();
                                    UpdateGrid();
                                    UpdateKeyframeWindow(false);
                                };

                                _displayedKeyframes.Add(display);
                            }
                            display.gameObject.SetActive(true);
                            ((RectTransform)display.gameObject.transform).anchoredPosition = new Vector2(_baseGridWidth * _zoomLevel * keyframePair.Key / 10f, ((RectTransform)interpolableDisplay.gameObject.transform).anchoredPosition.y);
                            display.keyframe = keyframePair.Value;
                            ++keyframeIndex;
                        }
                        ++interpolableIndex;
                        break;
                    case INodeType.Group:
                        GroupNode<InterpolableGroup> group = (GroupNode<InterpolableGroup>)node;
                        if (group.obj.expanded)
                            UpdateKeyframesTree(group.children, showAll, ref interpolableIndex, ref keyframeIndex);
                        break;
                }
            }
        }

        private void UpdateGridMaterial()
        {
            _gridImage.material.SetFloat("_TilingX", _duration / 10f);
            _gridImage.material.SetFloat("_BlockLength", _blockLength);
            _gridImage.material.SetFloat("_Divisions", _divisions);
            _gridImage.enabled = false;
            _gridImage.enabled = true;
        }

        private void SelectAddKeyframes(params KeyValuePair<float, Keyframe>[] keyframes)
        {
            SelectAddKeyframes((IEnumerable<KeyValuePair<float, Keyframe>>)keyframes);
        }

        private void SelectAddKeyframes(IEnumerable<KeyValuePair<float, Keyframe>> keyframes)
        {
            foreach (KeyValuePair<float, Keyframe> keyframe in keyframes)
            {
                int index = _selectedKeyframes.FindIndex(k => k.Value == keyframe.Value);
                if (index != -1)
                    _selectedKeyframes.RemoveAt(index);
                else
                    _selectedKeyframes.Add(keyframe);
            }
            _keyframeSelectionSize = _selectedKeyframes.Count < 2 ? 0 : _selectedKeyframes.Max(k => k.Key) - _selectedKeyframes.Min(k => k.Key);
            UpdateKeyframeSelection();
            UpdateKeyframeWindow();
        }

        private void SelectKeyframes(params KeyValuePair<float, Keyframe>[] keyframes)
        {
            SelectKeyframes((IEnumerable<KeyValuePair<float, Keyframe>>)keyframes);
        }

        private void SelectKeyframes(IEnumerable<KeyValuePair<float, Keyframe>> keyframes)
        {
            _selectedKeyframes.Clear();
            if (keyframes.Count() != 0)
                SelectAddKeyframes(keyframes);
            else
                CloseKeyframeWindow();
        }

        private void UpdateKeyframeSelection()
        {
            foreach (KeyframeDisplay display in _displayedKeyframes)
                display.image.color = _selectedKeyframes.Any(k => k.Value == display.keyframe) ? ThmKfSelected : (display.keyframe != null && display.keyframe.baked ? BakedKeyframeColor : ThmKfNormal);
        }

        private void ScaleKeyframeSelection(float scrollDelta)
        {
            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;
            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
            {
                if (pair.Key < min)
                    min = pair.Key;
                if (pair.Key > max)
                    max = pair.Key;
            }
            if (Mathf.Approximately(min, max))
                return;
            double currentSize = max - min;

            double newSize;
            bool conflicting;
            int multiplier = 1;
            do
            {
                conflicting = false;
                double sizeMultiplier = Math.Round(Math.Round(currentSize * 10) / _keyframeSelectionSize + multiplier * (scrollDelta > 0 ? 1 : -1)) / 10;
                bool clamped = false;
                if (sizeMultiplier < 0.1)
                {
                    clamped = true;
                    sizeMultiplier = 0.1;
                }
                newSize = sizeMultiplier * _keyframeSelectionSize;
                foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                {
                    float newTime = (float)(((pair.Key - min) * newSize) / currentSize + min);
                    if (FindOccupant(pair.Value.parent, newTime, pair.Value) != null)
                    {
                        conflicting = true;
                        ++multiplier;
                        break;
                    }
                }
                if (clamped && conflicting)
                    return;
            } while (conflicting);

            KfUndoBatchBegin(_selectedKeyframes.Select(k => k.Value.parent));
            for (int i = 0; i < _selectedKeyframes.Count; i++)
            {
                KeyValuePair<float, Keyframe> pair = _selectedKeyframes[i];
                float newTime = (float)(((pair.Key - min) * newSize) / currentSize + min);

                if (!TryMoveKeyframe(pair.Value, newTime))
                {
                    Logger.LogError("Scale to " + newTime + " failed despite passing the collision precheck");
                }
            }
            KfUndoBatchEnd("Scale keyframes");

            UpdateKeyframeWindow(false);
            UpdateGrid();
        }

        private void OnKeyframeContainerMouseDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Middle && Input.GetKey(KeyCode.LeftControl) == false && RectTransformUtility.ScreenPointToLocalPointInRectangle(_keyframesContainer, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            {
                float time = 10f * localPoint.x / (_baseGridWidth * _zoomLevel);
                if (Input.GetKey(KeyCode.LeftShift))
                {
                    float beat = _blockLength / _divisions;
                    float mod = time % beat;
                    if (mod / beat > 0.5f)
                        time += beat - mod;
                    else
                        time -= mod;
                }
                if (Input.GetKey(KeyCode.LeftAlt) && _selectedInterpolables.Count != 0)
                {
                    KfUndoBatchBegin(_selectedInterpolables);
                    foreach (Interpolable selectedInterpolable in _selectedInterpolables.ToArray())
                        TryAddKeyframe(selectedInterpolable, time);
                    KfUndoBatchEnd("Add keyframes");
                    UpdateGrid();
                }
                else
                {
                    if (_selectedInterpolables.Count != 0)
                        ClearSelectedInterpolables();
                    InterpolableModel model = null;
                    float distance = float.MaxValue;
                    foreach (InterpolableDisplay display in _displayedInterpolables)
                    {
                        if (!display.gameObject.activeSelf)
                            continue;
                        float distance2 = Mathf.Abs(localPoint.y - ((RectTransform)display.gameObject.transform).anchoredPosition.y);
                        if (distance2 < distance)
                        {
                            distance = distance2;
                            model = display.interpolable.obj;
                        }
                    }
                    foreach (InterpolableModelDisplay display in _displayedInterpolableModels)
                    {
                        if (!display.gameObject.activeSelf)
                            continue;
                        float distance2 = Mathf.Abs(localPoint.y - ((RectTransform)display.gameObject.transform).anchoredPosition.y);
                        if (distance2 < distance)
                        {
                            distance = distance2;
                            model = display.model;
                        }
                    }
                    if (model != null)
                    {
                        Interpolable interpolable;
                        if (model is Interpolable)
                            interpolable = (Interpolable)model;
                        else
                            interpolable = AddInterpolable(model);

                        if (interpolable != null)
                        {
                            TryAddKeyframe(interpolable, time);
                            UpdateGrid();
                        }
                    }
                }
            }
        }

        // Kept with its original signature: other plugins (ShalltyUtils undo/auto-keyframe) bind to
        // this method at compile time, so changing the return type would break them at runtime.
        private void AddKeyframe(Interpolable interpolable, float time)
        {
            AddKeyframeChecked(interpolable, time);
        }

        private bool AddKeyframeChecked(Interpolable interpolable, float time)
        {
            if (FindOccupant(interpolable, time, null) != null)
            {
                Logger.LogMessage("A keyframe already exists at " + time);
                return false;
            }
            KfUndoEntry kfUndo = KfUndoBegin(new[] { interpolable });
            try
            {
                Keyframe keyframe;
                KeyValuePair<float, Keyframe> pair = interpolable.keyframes.LastOrDefault(k => k.Key < time);
                object value = interpolable.GetValue();
                if (pair.Value != null)
                    keyframe = new Keyframe(value, interpolable, new AnimationCurve(pair.Value.curve.keys));
                else
                    keyframe = new Keyframe(value, interpolable, AnimationCurve.Linear(0f, 0f, 1f, 1f));
                interpolable.keyframes.Add(time, keyframe);
            }
            catch (Exception e)
            {
                Logger.LogError("couldn't add keyframe to interpolable with value:" + interpolable + "\n" + e);
                return false;
            }
            KfUndoFinish(kfUndo, "Add keyframe");
            try
            {
                UpdateGrid();
            }
            catch (Exception e)
            {
                // The keyframe is already stored, a broken redraw must not turn this into a failure.
                Logger.LogWarning("couldn't redraw the keyframe grid after adding a keyframe\n" + e);
            }
            return true;
        }

        /// <summary>
        /// Adds a keyframe and drops the track again when that failed on a track that has no
        /// keyframes yet. Third party plugins (MaterialEditor for example) can throw while reading
        /// the current value for the selected object; the leftover track cannot accept keyframes
        /// and is skipped on save, so it would only vanish silently after reloading the scene.
        /// </summary>
        private void TryAddKeyframe(Interpolable interpolable, float time)
        {
            if (interpolable == null)
                return;
            if (FindOccupant(interpolable, time, null) != null)
            {
                Logger.LogMessage("A keyframe already exists at " + time);
                return;
            }
            if (AddKeyframeChecked(interpolable, time))
                return;
            if (interpolable.keyframes.Count == 0)
            {
                string trackName = string.IsNullOrEmpty(interpolable.alias) ? interpolable.name : interpolable.alias;
                RemoveInterpolable(interpolable);
                ShowToast("Couldn't add keyframe, track removed: " + trackName + " (details in the log)");
            }
        }

        private void ShowToast(string message)
        {
            if (_ui == null || _timelineWindow == null)
                return;
            if (_toastText == null)
            {
                // 通知条不再浮在顶部标尺上：铺在窗口底部的横向滚动条这一层
                Transform main = _timelineWindow.Find("Main Container");
                Transform hbar = main != null ? main.Find("Scrollbar Horizontal") : null;
                Transform toastParent = hbar != null ? hbar.parent : _timelineWindow;

                _toastRoot = new GameObject("Timeline Toast Root(XUAIGNORETREE)", typeof(RectTransform));
                _toastRoot.transform.SetParent(toastParent, false);
                _toastRoot.transform.SetAsLastSibling();
                RectTransform toastRootRt = (RectTransform)_toastRoot.transform;
                if (hbar != null)
                {
                    RectTransform hrt = (RectTransform)hbar;
                    toastRootRt.anchorMin = hrt.anchorMin;
                    toastRootRt.anchorMax = hrt.anchorMax;
                    toastRootRt.offsetMin = hrt.offsetMin;
                    toastRootRt.offsetMax = hrt.offsetMax;
                }
                else
                {
                    toastRootRt.anchorMin = new Vector2(0f, 0f);
                    toastRootRt.anchorMax = new Vector2(1f, 0f);
                    toastRootRt.pivot = new Vector2(0.5f, 0f);
                    toastRootRt.anchoredPosition = Vector2.zero;
                    toastRootRt.sizeDelta = new Vector2(0f, 20f);
                }
                Image toastBg = _toastRoot.AddComponent<Image>();
                toastBg.sprite = ThmWhiteSprite();
                toastBg.type = Image.Type.Sliced;
                toastBg.color = UiPanelBg;
                toastBg.raycastTarget = false;
                ThmEnsureBorder(_toastRoot, UiBorder);

                _toastText = UIUtility.CreateText("Timeline Toast", _toastRoot.transform, "");
                _toastText.alignment = TextAnchor.MiddleCenter;
                _toastText.color = UiAccent;
                _toastText.fontSize = 12;
                _toastText.raycastTarget = false;
                RectTransform toastRect = _toastText.rectTransform;
                toastRect.anchorMin = Vector2.zero;
                toastRect.anchorMax = Vector2.one;
                toastRect.offsetMin = new Vector2(8f, 0f);
                toastRect.offsetMax = new Vector2(-8f, 0f);
            }
            _toastText.text = "\u180E" + message;
            _toastRoot.SetActive(true);
            _toastHideAt = Time.unscaledTime + 4f;
        }

        private void CopyKeyframes()
        {
            _copiedKeyframes.Clear();
            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                _copiedKeyframes.Add(new KeyValuePair<float, Keyframe>(pair.Key, new Keyframe(pair.Value)));
        }

        private void CutKeyframes()
        {
            CopyKeyframes();
            if (_selectedKeyframes.Count != 0)
                DeleteKeyframes(_selectedKeyframes, false);
        }

        private void PasteKeyframes()
        {
            if (_copiedKeyframes.Count == 0)
                return;
            List<KeyValuePair<float, Keyframe>> toSelect = new List<KeyValuePair<float, Keyframe>>();
            float time = _playbackTime % _duration;
            if (time == 0f && _playbackTime == _duration)
                time = _duration;
            float startOffset = _copiedKeyframes.Min(k => k.Key);
            bool insertMode = Input.GetKey(KeyCode.LeftAlt);
            if (insertMode == false && _copiedKeyframes.Any(k => k.Value.parent.keyframes.ContainsKey(time + k.Key - startOffset)))
                return;
            KfUndoBatchBegin(_copiedKeyframes.Select(k => k.Value.parent));
            if (insertMode)
            {
                float max = _copiedKeyframes.Max(k => k.Key);
                //// If they keyframe(s) that are at the end of the selection would conflict with any pushed keyframes (those that are currently on the cursor), then cancel
                //if (this._copiedKeyframes.Where(k => Mathf.Approximately(k.Key, max)).Any(k => k.Value.parent.keyframes.ContainsKey(time)))
                //    return;
                double duration = max - startOffset + (_blockLength / _divisions);
                foreach (IGrouping<Interpolable, KeyValuePair<float, Keyframe>> group in _copiedKeyframes.GroupBy(k => k.Value.parent))
                {
                    foreach (KeyValuePair<float, Keyframe> pair in @group.Key.keyframes.Reverse())
                    {
                        if (pair.Key >= time && !TryMoveKeyframe(pair.Value, (float)(pair.Key + duration)))
                            Logger.LogMessage("Couldn't make room at " + pair.Key + ": another keyframe already exists at " + (pair.Key + duration));
                    }
                }
            }
            foreach (KeyValuePair<float, Keyframe> pair in _copiedKeyframes)
            {
                float finalTime = time + pair.Key - startOffset;
                Keyframe newKeyframe = new Keyframe(pair.Value);
                pair.Value.parent.keyframes.Add(finalTime, newKeyframe);
                // This is dumb as shit but I have no choice
                toSelect.Add(new KeyValuePair<float, Keyframe>(finalTime, newKeyframe));
            }
            KfUndoBatchEnd("Paste keyframes");
            SelectKeyframes(toSelect);
            UpdateGrid();
        }

        // Destination times come from pixel round-trips, so a keyframe aimed exactly at another's
        // time can land ~2e-7 off. An exact SortedList lookup misses that and lets a near-duplicate
        // through, which is the collision this is meant to catch.
        private static Keyframe FindOccupant(Interpolable interpolable, float time, Keyframe self)
        {
            SortedList<float, Keyframe> keyframes = interpolable.keyframes;
            for (int i = 0; i < keyframes.Count; i++)
            {
                if (!Mathf.Approximately(keyframes.Keys[i], time))
                    continue;
                Keyframe candidate = keyframes.Values[i];
                if (candidate != self)
                    return candidate;
            }
            return null;
        }

        private bool TryMoveKeyframe(Keyframe keyframe, float destinationTime)
        {
            SortedList<float, Keyframe> keyframes = keyframe.parent.keyframes;
            if (FindOccupant(keyframe.parent, destinationTime, keyframe) != null)
                return false; // slot held by another keyframe: don't remove, don't orphan
            int index = keyframes.IndexOfValue(keyframe);
            if (index < 0)
                return false;
            KfUndoEntry kfUndo = KfUndoBegin(new[] { keyframe.parent });
            keyframes.RemoveAt(index);
            keyframes.Add(destinationTime, keyframe);
            int i = _selectedKeyframes.FindIndex(k => k.Value == keyframe);
            if (i != -1)
                _selectedKeyframes[i] = new KeyValuePair<float, Keyframe>(destinationTime, keyframe);
            KfUndoFinish(kfUndo, "Move keyframe");
            return true;
        }

        private void OnGridTopMouse(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && RectTransformUtility.ScreenPointToLocalPointInRectangle(_gridTop, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            {
                float time = 10f * localPoint.x / (_baseGridWidth * _zoomLevel);
                if (Input.GetKey(KeyCode.LeftShift))
                {
                    float beat = _blockLength / _divisions;
                    float mod = time % beat;
                    if (mod / beat > 0.5f)
                        time += beat - mod;
                    else
                        time -= mod;
                }
                time = Mathf.Clamp(time, 0, _duration);
                SeekPlaybackTime(time);
            }
        }

        private void OnResizeWindow(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && RectTransformUtility.ScreenPointToLocalPointInRectangle(_timelineWindow, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            {
                localPoint.x = Mathf.Clamp(localPoint.x, 615f, ((RectTransform)_ui.transform).rect.width * 0.85f);
                localPoint.y = Mathf.Clamp(localPoint.y, 330f, ((RectTransform)_ui.transform).rect.height * 0.85f);
                _timelineWindow.sizeDelta = localPoint;
            }
        }

        private void SeekPlaybackTime(float t)
        {
            if (t == _playbackTime)
                return;
            _playbackTime = t;
            _startTime = Time.time - _playbackTime;
            bool isPlaying = _isPlaying;
            _isPlaying = true;
            UpdateCursor();
            Interpolate(true);
            Interpolate(false);
            _isPlaying = isPlaying;
        }

        private void ToggleSingleFilesPanel()
        {
            _singleFilesPanel.SetActive(!_singleFilesPanel.activeSelf);
            if (_singleFilesPanel.activeSelf)
                UpdateSingleFilesPanel();
        }

        private void UpdateSingleFilesPanel()
        {
            if (Directory.Exists(_singleFilesFolder) == false)
                return;
            string[] files = Directory.GetFiles(_singleFilesFolder, "*.xml");
            int i = 0;
            for (; i < files.Length; i++)
            {
                SingleFileDisplay display;
                if (i < _displayedSingleFiles.Count)
                    display = _displayedSingleFiles[i];
                else
                {
                    display = new SingleFileDisplay();
                    display.toggle = GameObject.Instantiate(_singleFilePrefab).GetComponent<Toggle>();
                    display.toggle.gameObject.hideFlags = HideFlags.None;
                    display.text = display.toggle.GetComponentInChildren<Text>();

                    display.toggle.transform.SetParent(_singleFilesContainer);
                    display.toggle.transform.localScale = Vector3.one;
                    display.toggle.transform.localPosition = Vector3.zero;
                    display.toggle.group = _singleFilesContainer.GetComponent<ToggleGroup>();
                    _displayedSingleFiles.Add(display);
                }
                string fileName = Path.GetFileNameWithoutExtension(files[i]);

                display.toggle.gameObject.SetActive(true);
                display.toggle.onValueChanged = new Toggle.ToggleEvent();
                display.toggle.onValueChanged.AddListener(b =>
                {
                    if (display.toggle.isOn)
                        _singleFileNameField.text = fileName;
                });
                display.text.text = fileName;
            }

            for (; i < _displayedSingleFiles.Count; ++i)
                _displayedSingleFiles[i].toggle.gameObject.SetActive(false);
            UpdateSingleFileSelection();
        }

        private void UpdateSingleFileSelection()
        {
            foreach (SingleFileDisplay display in _displayedSingleFiles)
            {
                if (display.toggle.gameObject.activeSelf == false)
                    break;
                display.toggle.isOn = string.Compare(_singleFileNameField.text, display.text.text, StringComparison.OrdinalIgnoreCase) == 0;
            }
        }

        private void LoadSingleFile()
        {
            try
            {
                if (_selectedOCI == null)
                {
                    Logger.LogMessage("Can't load: No studio object is selected. This function loads timeline data for a single studio object.");
                    return;
                }

                string path = Path.Combine(_singleFilesFolder, _singleFileNameField.text + ".xml");
                if (File.Exists(path))
                {
                    LoadSingle(path);
                    Logger.LogMessage("File was loaded successfully.");
                }
                else
                {
                    Logger.LogMessage("Can't load: No file selected or the file no longer exists.");
                }
            }
            catch (Exception e)
            {
                Logger.LogMessage("Can't load: " + e.Message);
                Logger.LogError(e);
            }
        }

        private void SaveSingleFile()
        {
            try
            {
                if (_selectedOCI == null)
                {
                    Logger.LogMessage("Can't save: No studio object is selected. This function saves timeline data for a single studio object.");
                    return;
                }

                string selected = _singleFileNameField.text?.Trim();
                _singleFileNameField.text = selected;

                if (string.IsNullOrEmpty(selected) || selected.Intersect(Path.GetInvalidPathChars()).Any())
                {
                    Logger.LogMessage("Can't save: Provided name is empty or contains invalid characters.");
                    return;
                }

                if (Directory.Exists(_singleFilesFolder) == false)
                    Directory.CreateDirectory(_singleFilesFolder);

                string path = Path.Combine(_singleFilesFolder, selected + ".xml");

                SaveSingle(path);

                UpdateSingleFilesPanel();

                Logger.LogMessage("File was saved successfully.");
            }
            catch (Exception e)
            {
                Logger.LogMessage("Can't save: " + e.Message);
                Logger.LogError(e);
            }
        }

        private void DeleteSingleFile()
        {
            try
            {
                string path = Path.Combine(_singleFilesFolder, _singleFileNameField.text + ".xml");
                if (File.Exists(path))
                {
                    UIUtility.DisplayConfirmationDialog(result =>
                    {
                        if (result)
                        {
                            File.Delete(path);
                            _singleFileNameField.text = "";
                            UpdateSingleFilesPanel();
                            Logger.LogMessage("File was deleted successfully.");
                        }
                    }, "Are you sure you want to delete this file?");
                }
                else
                {
                    Logger.LogMessage("Can't delete: No file selected or the file no longer exists.");
                }
            }
            catch (Exception e)
            {
                Logger.LogMessage("Can't delete: " + e.Message);
                Logger.LogError(e);
            }
        }
        #endregion

        #region Keyframe Window
        private void OpenKeyframeWindow()
        {
            if (_keyframeWindow.activeSelf == false)
            {
                _keyframeWindow.gameObject.SetActive(true);
                _kfWindowOpenFrame = Time.frameCount;
            }
        }

        private void CloseKeyframeWindow()
        {
            _keyframeWindow.gameObject.SetActive(false);
            _selectedKeyframeCurvePointIndex = -1;
        }

        private void SelectPreviousKeyframe()
        {
            if (_selectedKeyframes.Count != 1)
                return;

            KeyValuePair<float, Keyframe> firstSelected = _selectedKeyframes[0];
            KeyValuePair<float, Keyframe> keyframe = firstSelected.Value.parent.keyframes.LastOrDefault(f => f.Key < firstSelected.Key);
            if (keyframe.Value != null)
                SelectKeyframes(keyframe);
        }

        private void SelectNextKeyframe()
        {
            if (_selectedKeyframes.Count != 1)
                return;

            KeyValuePair<float, Keyframe> firstSelected = _selectedKeyframes[0];
            KeyValuePair<float, Keyframe> keyframe = firstSelected.Value.parent.keyframes.FirstOrDefault(f => f.Key > firstSelected.Key);
            if (keyframe.Value != null)
                SelectKeyframes(keyframe);
        }

        private void UseCurrentTime()
        {
            float currentTime = _playbackTime % _duration;
            if (currentTime == 0f && _playbackTime == _duration)
                currentTime = _duration;
            SaveKeyframeTime(currentTime);
            UpdateKeyframeTimeTextField();
        }

        private void DragAtCurrentTime()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            float currentTime = _playbackTime % _duration;
            if (currentTime == 0f && _playbackTime == _duration)
                currentTime = _duration;
            float min = _selectedKeyframes.Min(k => k.Key);

            // Checking if all keyframes can be moved.
            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
            {
                Keyframe potentialDuplicateKeyframe;
                float time = currentTime + pair.Key - min;
                if (pair.Value.parent.keyframes.TryGetValue(time, out potentialDuplicateKeyframe) && potentialDuplicateKeyframe != pair.Value)
                    return;
            }

            KfUndoEntry kfUndo = KfUndoBegin(_selectedKeyframes.Select(k => k.Value.parent));
            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                pair.Value.parent.keyframes.Remove(pair.Key);

            for (int i = 0; i < _selectedKeyframes.Count; i++)
            {
                KeyValuePair<float, Keyframe> pair = _selectedKeyframes[i];
                float time = currentTime + pair.Key - min;
                pair.Value.parent.keyframes.Add(time, pair.Value);
                _selectedKeyframes[i] = new KeyValuePair<float, Keyframe>(time, pair.Value);
            }

            KfUndoFinish(kfUndo, "Drag keyframes to current time");
            UpdateKeyframeTimeTextField();
            this.ExecuteDelayed2(UpdateCursor2);
            UpdateGrid();
        }

        private void UpdateSelectedKeyframeTime(string s)
        {
            float time = ParseTime(_keyframeTimeTextField.text);
            if (time < 0)
                return;
            SaveKeyframeTime(time);
        }

        private void UseCurrentValue()
        {
            KfUndoEntry kfUndo = KfUndoBegin(_selectedKeyframes.Select(k => k.Value.parent), _selectedKeyframes.Select(k => k.Value));
            if (_selectedKeyframes.Count > 0 && _selectedKeyframes.All(k => k.Value.parent.IsLoopConfigTrack()))
            {
                // Loop config: cycle to next registered tag instead of GetValue()
                List<string> tags = CollectAllTrackTags();
                if (tags.Count == 0)
                {
                    LoopLog("Use Current: no tags on business tracks");
                    return;
                }
                string cur = Interpolable.NormalizeTag(_selectedKeyframes[0].Value.value as string ?? "");
                int idx = tags.IndexOf(cur);
                string next = tags[(idx + 1) % tags.Count];
                foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                    pair.Value.value = next;
                LoopLog("Use Current cycled tag to [" + next + "]");
                KfUndoFinish(kfUndo, "Use current value");
                UpdateKeyframeValueText();
                return;
            }

            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                pair.Value.value = pair.Value.parent.GetValue();
            KfUndoFinish(kfUndo, "Use current value");
            UpdateKeyframeValueText();
        }

        private void OnCurveMouseDown(PointerEventData eventData)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            if (eventData.button == PointerEventData.InputButton.Middle && Input.GetKey(KeyCode.LeftControl) == false && RectTransformUtility.ScreenPointToLocalPointInRectangle(_curveContainer.rectTransform, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            {
                float time = localPoint.x / _curveContainer.rectTransform.rect.width;
                float value = localPoint.y / _curveContainer.rectTransform.rect.height;
                if (Input.GetKey(KeyCode.LeftShift))
                {
                    float mod = time % _curveGridCellSizePercent;
                    if (mod / _curveGridCellSizePercent > 0.5f)
                        time += _curveGridCellSizePercent - mod;
                    else
                        time -= mod;
                    mod = value % _curveGridCellSizePercent;
                    if (mod / _curveGridCellSizePercent > 0.5f)
                        value += _curveGridCellSizePercent - mod;
                    else
                        value -= mod;
                }
                UnityEngine.Keyframe curveKey = new UnityEngine.Keyframe(time, value);
                if (curveKey.time < 0 || curveKey.time > 1 || curveKey.value < 0 || curveKey.value > 1)
                    return;
                _selectedKeyframeCurvePointIndex = _selectedKeyframes[0].Value.curve.AddKey(curveKey);
                SaveKeyframeCurve();
                UpdateCurve();
            }
        }

        private void UpdateCurvePointTime(string s)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex >= 1 && _selectedKeyframeCurvePointIndex < curve.length - 1)
            {
                UnityEngine.Keyframe curveKey = curve[_selectedKeyframeCurvePointIndex];
                float v;
                if (float.TryParse(_curveTimeInputField.text, out v))
                {
                    v = Mathf.Clamp(v, 0.001f, 0.999f);
                    if (!curve.keys.Any(k => k.time == v))
                    {
                        curveKey.time = v;
                        curve.RemoveKey(_selectedKeyframeCurvePointIndex);
                        _selectedKeyframeCurvePointIndex = curve.AddKey(curveKey);
                        SaveKeyframeCurve();
                    }
                }
            }
            UpdateCurvePointTime();
            UpdateCurve();
        }

        private void UpdateCurvePointTime(float f)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex >= 1 && _selectedKeyframeCurvePointIndex < curve.length - 1)
            {
                UnityEngine.Keyframe curveKey = curve[_selectedKeyframeCurvePointIndex];
                float v = Mathf.Clamp(_curveTimeSlider.value, 0.001f, 0.999f);
                if (curve.keys.Any(k => k.time == v) == false)
                {
                    curveKey.time = v;
                    curve.RemoveKey(_selectedKeyframeCurvePointIndex);
                    _selectedKeyframeCurvePointIndex = curve.AddKey(curveKey);
                    SaveKeyframeCurve();
                }
            }
            UpdateCurvePointTime();
            UpdateCurve();
        }

        private void UpdateCurvePointTime()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            UnityEngine.Keyframe curveKey;
            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex != -1 && _selectedKeyframeCurvePointIndex < curve.length)
                curveKey = curve[_selectedKeyframeCurvePointIndex];
            else
                curveKey = new UnityEngine.Keyframe();
            _curveTimeInputField.text = curveKey.time.ToString("0.00000");
            _curveTimeSlider.SetValueNoCallback(curveKey.time);
        }

        private void UpdateCurvePointValue(string s)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex >= 1 && _selectedKeyframeCurvePointIndex < curve.length - 1)
            {
                UnityEngine.Keyframe curveKey = curve[_selectedKeyframeCurvePointIndex];
                float v;
                if (float.TryParse(_curveValueInputField.text, out v))
                {
                    curveKey.value = v;
                    curve.RemoveKey(_selectedKeyframeCurvePointIndex);
                    _selectedKeyframeCurvePointIndex = curve.AddKey(curveKey);
                    SaveKeyframeCurve();
                }
            }
            UpdateCurvePointValue();
            UpdateCurve();
        }

        private void UpdateCurvePointValue(float f)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex >= 1 && _selectedKeyframeCurvePointIndex < curve.length - 1)
            {
                UnityEngine.Keyframe curveKey = curve[_selectedKeyframeCurvePointIndex];
                curveKey.value = _curveValueSlider.value;
                curve.RemoveKey(_selectedKeyframeCurvePointIndex);
                _selectedKeyframeCurvePointIndex = curve.AddKey(curveKey);
                SaveKeyframeCurve();
            }
            UpdateCurvePointValue();
            UpdateCurve();
        }

        private void UpdateCurvePointValue()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            UnityEngine.Keyframe curveKey;
            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex != -1 && _selectedKeyframeCurvePointIndex < curve.length)
                curveKey = curve[_selectedKeyframeCurvePointIndex];
            else
                curveKey = new UnityEngine.Keyframe();
            _curveValueInputField.text = curveKey.value.ToString("0.00000");
            _curveValueSlider.SetValueNoCallback(curveKey.value);
        }

        private void UpdateCurvePointInTangent(string s)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex != -1 && _selectedKeyframeCurvePointIndex < curve.length)
            {
                UnityEngine.Keyframe curveKey = curve[_selectedKeyframeCurvePointIndex];
                float v;
                if (float.TryParse(_curveInTangentInputField.text, out v))
                {
                    if (v == 90f || v == -90f)
                        curveKey.inTangent = float.NegativeInfinity;
                    else
                        curveKey.inTangent = Mathf.Tan(v * Mathf.Deg2Rad);
                    curve.RemoveKey(_selectedKeyframeCurvePointIndex);
                    _selectedKeyframeCurvePointIndex = curve.AddKey(curveKey);
                    SaveKeyframeCurve();
                }
            }
            UpdateCurvePointInTangent();
            UpdateCurve();
        }

        private void UpdateCurvePointInTangent(float f)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex != -1 && _selectedKeyframeCurvePointIndex < curve.length)
            {
                UnityEngine.Keyframe curveKey = curve[_selectedKeyframeCurvePointIndex];
                if (_curveInTangentSlider.value == 90f || _curveInTangentSlider.value == -90f)
                    curveKey.inTangent = float.PositiveInfinity;
                else
                    curveKey.inTangent = Mathf.Tan(_curveInTangentSlider.value * Mathf.Deg2Rad);
                curve.RemoveKey(_selectedKeyframeCurvePointIndex);
                _selectedKeyframeCurvePointIndex = curve.AddKey(curveKey);
                SaveKeyframeCurve();
            }
            UpdateCurvePointInTangent();
            UpdateCurve();
        }

        private void UpdateCurvePointInTangent()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            UnityEngine.Keyframe curveKey;
            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex != -1 && _selectedKeyframeCurvePointIndex < curve.length)
                curveKey = curve[_selectedKeyframeCurvePointIndex];
            else
                curveKey = new UnityEngine.Keyframe();
            float v = Mathf.Atan(curveKey.inTangent) * Mathf.Rad2Deg;
            _curveInTangentInputField.text = v.ToString("0.000");
            _curveInTangentSlider.SetValueNoCallback(v);
        }

        private void UpdateCurvePointOutTangent(string s)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex != -1 && _selectedKeyframeCurvePointIndex < curve.length)
            {
                UnityEngine.Keyframe curveKey = curve[_selectedKeyframeCurvePointIndex];
                float v;
                if (float.TryParse(_curveOutTangentInputField.text, out v))
                {
                    if (v == 90f || v == -90f)
                        curveKey.outTangent = float.NegativeInfinity;
                    else
                        curveKey.outTangent = Mathf.Tan(v * Mathf.Deg2Rad);
                    curve.RemoveKey(_selectedKeyframeCurvePointIndex);
                    _selectedKeyframeCurvePointIndex = curve.AddKey(curveKey);
                    SaveKeyframeCurve();
                }
            }
            UpdateCurvePointOutTangent();
            UpdateCurve();
        }

        private void UpdateCurvePointOutTangent(float f)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex != -1 && _selectedKeyframeCurvePointIndex < curve.length)
            {
                UnityEngine.Keyframe curveKey = curve[_selectedKeyframeCurvePointIndex];
                if (_curveOutTangentSlider.value == 90f || _curveOutTangentSlider.value == -90f)
                    curveKey.outTangent = float.NegativeInfinity;
                else
                    curveKey.outTangent = Mathf.Tan(_curveOutTangentSlider.value * Mathf.Deg2Rad);
                curve.RemoveKey(_selectedKeyframeCurvePointIndex);
                _selectedKeyframeCurvePointIndex = curve.AddKey(curveKey);
                SaveKeyframeCurve();
            }
            UpdateCurvePointOutTangent();
            UpdateCurve();
        }

        private void UpdateCurvePointOutTangent()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            UnityEngine.Keyframe curveKey;
            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            if (_selectedKeyframeCurvePointIndex != -1 && _selectedKeyframeCurvePointIndex < curve.length)
                curveKey = curve[_selectedKeyframeCurvePointIndex];
            else
                curveKey = new UnityEngine.Keyframe();
            float v = Mathf.Atan(curveKey.outTangent) * Mathf.Rad2Deg;
            _curveOutTangentInputField.text = v.ToString("0.000");
            _curveOutTangentSlider.SetValueNoCallback(v);
        }

        private void CopyKeyframeCurve()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            _copiedKeyframeCurve.keys = _selectedKeyframes[0].Value.curve.keys;
        }

        private void PasteKeyframeCurve()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            _selectedKeyframes[0].Value.curve.keys = _copiedKeyframeCurve.keys;
            SaveKeyframeCurve();
            UpdateCurve();
        }

        private void InvertKeyframeCurve()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            UnityEngine.Keyframe[] keys = curve.keys;
            for (int i = 0; i < keys.Length; i++)
            {
                UnityEngine.Keyframe key = keys[i];
                key.time = 1 - key.time;
                key.value = 1 - key.value;
                float tmp = key.inTangent;
                key.inTangent = key.outTangent;
                key.outTangent = tmp;
                keys[i] = key;
            }

            Array.Reverse(keys);
            curve.keys = keys;
            SaveKeyframeCurve();
            UpdateCurve();
        }

        private void ApplyKeyframeCurvePreset(AnimationCurve preset)
        {
            if (_selectedKeyframes.Count == 0)
                return;

            _selectedKeyframes[0].Value.curve = new AnimationCurve(preset.keys);
            SaveKeyframeCurve();
            UpdateCurve();
        }

        private void UpdateCursor2()
        {
            if (!_keyframeWindow.activeSelf)
                return;
            if (_selectedKeyframes.Count == 1)
            {
                KeyValuePair<float, Keyframe> selectedKeyframe = _selectedKeyframes[0];

                if (_playbackTime >= selectedKeyframe.Key)
                {
                    KeyValuePair<float, Keyframe> after = selectedKeyframe.Value.parent.keyframes.FirstOrDefault(k => k.Key > selectedKeyframe.Key);
                    if (after.Value != null && _playbackTime <= after.Key)
                    {
                        _cursor2.gameObject.SetActive(true);

                        float normalizedTime = (_playbackTime - selectedKeyframe.Key) / (after.Key - selectedKeyframe.Key);
                        _cursor2.anchoredPosition = new Vector2(normalizedTime * _curveContainer.rectTransform.rect.width, _cursor2.anchoredPosition.y);
                    }
                    else
                        _cursor2.gameObject.SetActive(false);
                }
                else
                    _cursor2.gameObject.SetActive(false);
            }
            else
                _cursor2.gameObject.SetActive(false);
        }

        private void DeleteSelectedKeyframes()
        {
            UIUtility.DisplayConfirmationDialog(result =>
                    {
                        if (result)
                            DeleteKeyframes(_selectedKeyframes);
                    }, _selectedKeyframes.Count == 1 ? "Are you sure you want to delete this Keyframe?" : "Are you sure you want to delete these Keyframes?"
            );
        }

        private void DeleteKeyframes(params KeyValuePair<float, Keyframe>[] keyframes)
        {
            DeleteKeyframes((IEnumerable<KeyValuePair<float, Keyframe>>)keyframes);
        }

        private void DeleteKeyframes(IEnumerable<KeyValuePair<float, Keyframe>> keyframes, bool removeInterpolables = true)
        {
            keyframes = keyframes.ToList();
            KfUndoBatchBegin(keyframes.Where(k => k.Value != null).Select(k => k.Value.parent));
            Dictionary<Interpolable, float> deletedMin = new Dictionary<Interpolable, float>();
            Dictionary<Interpolable, float> deletedMax = new Dictionary<Interpolable, float>();
            foreach (KeyValuePair<float, Keyframe> pair in keyframes)
            {
                if (pair.Value == null) //Just a safeguard.
                    continue;
                Interpolable parent = pair.Value.parent;
                if (!deletedMin.TryGetValue(parent, out float pMin) || pair.Key < pMin)
                    deletedMin[parent] = pair.Key;
                if (!deletedMax.TryGetValue(parent, out float pMax) || pair.Key > pMax)
                    deletedMax[parent] = pair.Key;
                try
                {
                    parent.keyframes.Remove(pair.Key);
                    if (removeInterpolables && parent.keyframes.Count == 0)
                        RemoveInterpolable(parent);
                }
                catch (Exception e)
                {
                    Logger.LogError("Couldn't delete keyframe with time \"" + pair.Key + "\" and value \"" + pair.Value + "\" from interpolable \"" + parent + "\"\n" + e);
                }
            }

            if (Input.GetKey(KeyCode.LeftAlt))
            {
                float step = _blockLength / _divisions;
                foreach (Interpolable parent in deletedMin.Keys)
                {
                    float parentMin = deletedMin[parent];
                    // Spans a non-contiguous selection as one block, so the shift can overshoot past zero.
                    double duration = deletedMax[parent] - parentMin + step;
                    foreach (KeyValuePair<float, Keyframe> pair in parent.keyframes.ToList())
                    {
                        if (pair.Key <= parentMin)
                            continue;
                        float newTime = (float)(pair.Key - duration);
                        if (newTime < 0f)
                            Logger.LogMessage("Couldn't close gap at " + pair.Key + ": " + newTime + " is before the start of the timeline");
                        else if (!TryMoveKeyframe(pair.Value, newTime))
                            Logger.LogMessage("Couldn't close gap at " + pair.Key + ": another keyframe already exists at " + newTime);
                    }
                }
            }
            _selectedKeyframes.RemoveAll(elem => elem.Value == null || keyframes.Any(k => k.Value == elem.Value));

            KfUndoBatchEnd("Delete keyframe(s)");
            UpdateGrid();
            UpdateKeyframeWindow(false);
        }

        private void SaveKeyframeTime(float time)
        {
            KfUndoEntry kfUndo = KfUndoBegin(_selectedKeyframes.Select(k => k.Value.parent));
            for (int i = 0; i < _selectedKeyframes.Count; i++)
            {
                KeyValuePair<float, Keyframe> pair = _selectedKeyframes[i];
                Keyframe potentialDuplicateKeyframe;
                if (pair.Value.parent.keyframes.TryGetValue(time, out potentialDuplicateKeyframe) && potentialDuplicateKeyframe != pair.Value)
                    continue;
                pair.Value.parent.keyframes.Remove(pair.Key);
                pair.Value.parent.keyframes.Add(time, pair.Value);
                _selectedKeyframes[i] = new KeyValuePair<float, Keyframe>(time, pair.Value);
            }

            KfUndoFinish(kfUndo, "Change keyframe time");
            UpdateKeyframeTimeTextField();
            this.ExecuteDelayed2(UpdateCursor2);
            UpdateGrid();
        }

        private void SaveKeyframeCurve()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve modifiedCurve = _selectedKeyframes[0].Value.curve;
            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                pair.Value.curve = new AnimationCurve(modifiedCurve.keys);
        }

        private void UpdateKeyframeWindow(bool changeShowState = true)
        {
            if (_selectedKeyframes.Count == 0)
            {
                CloseKeyframeWindow();
                return;
            }
            if (changeShowState)
                OpenKeyframeWindow();

            IEnumerable<IGrouping<Interpolable, KeyValuePair<float, Keyframe>>> interpolableGroups = _selectedKeyframes.GroupBy(e => e.Value.parent);
            bool singleInterpolable = interpolableGroups.Count() == 1;
            Interpolable first = interpolableGroups.First().Key;
            _keyframeInterpolableNameText.text = singleInterpolable ? (string.IsNullOrEmpty(first.alias) ? first.name : first.alias) : "多个轨道";
            _keyframeSelectPrevButton.interactable = _selectedKeyframes.Count == 1;
            _keyframeSelectNextButton.interactable = _selectedKeyframes.Count == 1;
            _keyframeTimeTextField.interactable = interpolableGroups.All(g => g.Count() == 1);
            _keyframeUseCurrentTimeButton.interactable = _keyframeTimeTextField.interactable;
            _keyframeDeleteButtonText.text = _selectedKeyframes.Count == 1 ? "删除" : "全部删除";

            UpdateKeyframeTimeTextField();
            UpdateKeyframeValueText();
            this.ExecuteDelayed2(UpdateCurve);
            this.ExecuteDelayed2(UpdateCursor2);
        }

        private void UpdateKeyframeTimeTextField()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            float t = _selectedKeyframes[0].Key;
            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
            {
                if (t != pair.Key)
                {
                    _keyframeTimeTextField.text = "多个时间";
                    return;
                }
            }
            _keyframeTimeTextField.text = $"{Mathf.FloorToInt(t / 60):00}:{t % 60:00.########}";
        }

        private void UpdateKeyframeValueText()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            object v = _selectedKeyframes[0].Value.value;
            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
            {
                if (v == null && pair.Value.value == null)
                    continue;
                if (v == null || pair.Value.value == null || v.Equals(pair.Value.value) == false)
                {
                    _keyframeValueText.text = "\u180E" + "多个数值";
                    RebuildKeyframeTagSelectUI();
                    KfEditSyncField(null);
                    return;
                }
            }
            bool loopCfgSelection = _selectedKeyframes.Count > 0 && _selectedKeyframes.All(k => k.Value.parent.IsLoopConfigTrack());
            _keyframeValueText.text = "\u180E" + (v != null ? (loopCfgSelection && v is string ? DescribeMarkerValueText(v) : v.ToString()) : "null");
            RebuildKeyframeTagSelectUI();
            KfEditSyncField(v);
        }

        private void UpdateCurve()
        {
            if (_selectedKeyframes.Count == 0)
                return;

            AnimationCurve curve = _selectedKeyframes[0].Value.curve;
            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
            {
                if (CompareCurves(curve, pair.Value.curve) == false)
                {
                    curve = null;
                    break;
                }
            }
            int length = 0;
            if (curve != null)
            {
                length = curve.length;
                for (int i = 0; i < _curveTexture.width; i++)
                {
                    float v = curve.Evaluate(i / (_curveTexture.width - 1f));
                    _curveTexture.SetPixel(i, 0, new Color(v, v, v, v));
                }
            }
            else
            {
                for (int i = 0; i < _curveTexture.width; i++)
                    _curveTexture.SetPixel(i, 0, new Color(2f, 2f, 2f, 2f));
            }

            _curveTexture.Apply(false);
            _curveContainer.material.mainTexture = _curveTexture;
            _curveContainer.enabled = false;
            _curveContainer.enabled = true;

            int displayIndex = 0;
            for (int i = 0; i < length; ++i)
            {
                UnityEngine.Keyframe curveKeyframe = curve[i];
                CurveKeyframeDisplay display;
                if (displayIndex < _displayedCurveKeyframes.Count)
                    display = _displayedCurveKeyframes[displayIndex];
                else
                {
                    display = new CurveKeyframeDisplay();
                    display.gameObject = GameObject.Instantiate(_curveKeyframePrefab);
                    display.gameObject.hideFlags = HideFlags.None;
                    display.image = display.gameObject.transform.Find("RawImage").GetComponent<RawImage>();

                    display.gameObject.transform.SetParent(_curveContainer.transform);
                    display.gameObject.transform.localScale = Vector3.one;
                    display.gameObject.transform.localPosition = Vector3.zero;

                    display.pointerDownHandler = display.gameObject.AddComponent<PointerDownHandler>();
                    display.scrollHandler = display.gameObject.AddComponent<ScrollHandler>();
                    display.dragHandler = display.gameObject.AddComponent<DragHandler>();
                    display.pointerEnterHandler = display.gameObject.AddComponent<PointerEnterHandler>();

                    _displayedCurveKeyframes.Add(display);
                }

                int i1 = i;
                display.pointerDownHandler.onPointerDown = (e) =>
                {
                    if (e.button == PointerEventData.InputButton.Left)
                    {
                        _selectedKeyframeCurvePointIndex = i1;
                        UpdateCurve();
                    }
                    if (i1 == 0 || i1 == curve.length - 1)
                        return;
                    if (e.button == PointerEventData.InputButton.Middle && Input.GetKey(KeyCode.LeftControl))
                    {
                        foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                            pair.Value.curve.RemoveKey(i1);
                        UpdateCurve();
                    }
                };
                display.scrollHandler.onScroll = (e) =>
                {
                    UnityEngine.Keyframe k = curve[i1];
                    float offset = e.scrollDelta.y > 0 ? Mathf.PI / 180f : -Mathf.PI / 180f;
                    foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                        pair.Value.curve.RemoveKey(i1);
                    if (Input.GetKey(KeyCode.LeftControl))
                        k.inTangent = Mathf.Tan(Mathf.Atan(k.inTangent) + offset);
                    else if (Input.GetKey(KeyCode.LeftAlt))
                        k.outTangent = Mathf.Tan(Mathf.Atan(k.outTangent) + offset);
                    else
                    {
                        k.inTangent = Mathf.Tan(Mathf.Atan(k.inTangent) + offset);
                        k.outTangent = Mathf.Tan(Mathf.Atan(k.outTangent) + offset);
                    }
                    foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                        pair.Value.curve.AddKey(k);
                    UpdateCurve();
                };
                display.dragHandler.onDrag = (e) =>
                {
                    if (i1 == 0 || i1 == curve.length - 1)
                        return;
                    Vector2 localPoint;
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_curveContainer.rectTransform, e.position, e.pressEventCamera, out localPoint))
                    {
                        localPoint.x = Mathf.Clamp(localPoint.x, 0f, _curveContainer.rectTransform.rect.width);
                        localPoint.y = Mathf.Clamp(localPoint.y, 0f, _curveContainer.rectTransform.rect.height);
                        if (Input.GetKey(KeyCode.LeftShift))
                        {
                            Vector2 curveGridCellSize = new Vector2(_curveContainer.rectTransform.rect.width * _curveGridCellSizePercent, _curveContainer.rectTransform.rect.height * _curveGridCellSizePercent);
                            float mod = localPoint.x % curveGridCellSize.x;
                            if (mod / curveGridCellSize.x > 0.5f)
                                localPoint.x += curveGridCellSize.x - mod;
                            else
                                localPoint.x -= mod;
                            mod = localPoint.y % curveGridCellSize.y;
                            if (mod / curveGridCellSize.y > 0.5f)
                                localPoint.y += curveGridCellSize.y - mod;
                            else
                                localPoint.y -= mod;
                        }
                        ((RectTransform)display.gameObject.transform).anchoredPosition = localPoint;
                    }
                };
                display.dragHandler.onEndDrag = (e) =>
                {
                    if (i1 == 0 || i1 == curve.length - 1)
                        return;
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_curveContainer.rectTransform, e.position, e.pressEventCamera, out Vector2 localPoint))
                    {

                        float time = localPoint.x / _curveContainer.rectTransform.rect.width;
                        float value = localPoint.y / _curveContainer.rectTransform.rect.height;
                        if (Input.GetKey(KeyCode.LeftShift))
                        {
                            float mod = time % _curveGridCellSizePercent;
                            if (mod / _curveGridCellSizePercent > 0.5f)
                                time += _curveGridCellSizePercent - mod;
                            else
                                time -= mod;
                            mod = value % _curveGridCellSizePercent;
                            if (mod / _curveGridCellSizePercent > 0.5f)
                                value += _curveGridCellSizePercent - mod;
                            else
                                value -= mod;
                        }
                        if (time > 0 && time < 1 && value >= 0 && value <= 1 && curve.keys.Any(k => k.time == time) == false)
                        {
                            UnityEngine.Keyframe curveKey = curve[i1];
                            curveKey.time = time;
                            curveKey.value = value;
                            foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                            {
                                pair.Value.curve.RemoveKey(i1);
                                pair.Value.curve.AddKey(curveKey);
                            }
                        }
                        UpdateCurve();
                    }
                };
                // Hover tooltip on curve keyframes removed for the same reason as the track one:
                // the shared tooltip panel sits at the mouse cursor with raycastTarget enabled and
                // UpdateCurve() recycles curve displays while hovered without firing OnPointerExit,
                // leaving it stuck to the cursor everywhere. Tangent values remain in the Keyframe Window.
                display.image.color = i == _selectedKeyframeCurvePointIndex ? ThmKfSelected : UiAccent;
                display.gameObject.SetActive(true);
                ((RectTransform)display.gameObject.transform).anchoredPosition = new Vector2(curveKeyframe.time * _curveContainer.rectTransform.rect.width, curveKeyframe.value * _curveContainer.rectTransform.rect.height);
                ++displayIndex;
            }
            for (; displayIndex < _displayedCurveKeyframes.Count; ++displayIndex)
                _displayedCurveKeyframes[displayIndex].gameObject.SetActive(false);

            UpdateCurvePointTime();
            UpdateCurvePointValue();
            UpdateCurvePointInTangent();
            UpdateCurvePointOutTangent();
        }

        private bool CompareCurves(AnimationCurve x, AnimationCurve y)
        {
            if (x.length != y.length)
                return false;
            for (int i = 0; i < x.length; i++)
            {
                UnityEngine.Keyframe keyX = x.keys[i];
                UnityEngine.Keyframe keyY = y.keys[i];
                if (keyX.time != keyY.time ||
                    keyX.value != keyY.value ||
                    keyX.inTangent != keyY.inTangent ||
                    keyX.outTangent != keyY.outTangent)
                    return false;
            }
            return true;
        }

        #endregion

        #endregion

        #region Saves

#if KOIKATSU || AISHOUJO || HONEYSELECT2
        private void OnSceneLoad(string path)
        {
            var node = GetSceneInfo() ?? new XmlDocument().CreateElement("root");
            SceneLoad(path, node);
        }
            
        private void OnSceneImport(string path)
        {
            var node = GetSceneInfo();
            if (node == null)
                return;
            SceneImport(path, node);
        }

        private static XmlNode GetSceneInfo()
        {
            PluginData data = ExtendedSave.GetSceneExtendedDataById(_extSaveKey);
            if (data == null)
                return null;
            XmlDocument doc = new XmlDocument();
            doc.LoadXml((string)data.data["sceneInfo"]);
            return doc.FirstChild;
        }

        private void OnSceneSave(string path)
        {
            using (StringWriter stringWriter = new StringWriter())
            using (XmlTextWriter xmlWriter = new XmlTextWriter(stringWriter))
            {

                xmlWriter.WriteStartElement("root");
                SceneWrite(path, xmlWriter);
                xmlWriter.WriteEndElement();

                PluginData data = new PluginData();
                data.version = Timeline._saveVersion;
                data.data.Add("sceneInfo", stringWriter.ToString());
                ExtendedSave.SetSceneExtendedDataById(_extSaveKey, data);
            }
        }
#endif

        private void SceneLoad(string path, XmlNode node)
        {
            if (node == null)
                return;
            this.ExecuteDelayed2(() =>
            {
                _interpolables.Clear();
                _interpolablesTree.Clear();
                _selectedOCI = null;
                _selectedKeyframes.Clear();

                List<KeyValuePair<int, ObjectCtrlInfo>> dic = new SortedDictionary<int, ObjectCtrlInfo>(Studio.Studio.Instance.dicObjectCtrl).ToList();
                SceneLoad(node, dic);

                UpdateInterpolablesView();
                CloseKeyframeWindow();
            }, 20);
        }

        private void SceneImport(string path, XmlNode node)
        {
            Dictionary<int, ObjectCtrlInfo> toIgnore = new Dictionary<int, ObjectCtrlInfo>(Studio.Studio.Instance.dicObjectCtrl);
            this.ExecuteDelayed2(() =>
            {
                List<KeyValuePair<int, ObjectCtrlInfo>> dic = Studio.Studio.Instance.dicObjectCtrl.Where(e => toIgnore.ContainsKey(e.Key) == false).OrderBy(e => SceneInfo_Import_Patches._newToOldKeys[e.Key]).ToList();
                SceneLoad(node, dic);

                UpdateInterpolablesView();
            }, 20);
        }

        private void SceneWrite(string path, XmlTextWriter writer)
        {
            List<KeyValuePair<int, ObjectCtrlInfo>> dic = new SortedDictionary<int, ObjectCtrlInfo>(Studio.Studio.Instance.dicObjectCtrl).ToList();
            writer.WriteAttributeString("duration", XmlConvert.ToString(_duration));
            writer.WriteAttributeString("blockLength", XmlConvert.ToString(_blockLength));
            writer.WriteAttributeString("divisions", XmlConvert.ToString(_divisions));
            writer.WriteAttributeString("timeScale", XmlConvert.ToString(Time.timeScale));
            WriteLoopGroupsXml(writer);
            WriteLegacyTagScales(writer);
            foreach (INode node in _interpolablesTree.tree)
                WriteInterpolableTree(node, writer, dic);
        }

        private void SceneLoad(XmlNode node, List<KeyValuePair<int, ObjectCtrlInfo>> dic)
        {
            ReadLoopGroupsXml(node);
            ReadInterpolableTree(node, dic);
            AutoMigrateLegacyGroups();

            if (node.Attributes["duration"] != null)
                _duration = XmlConvert.ToSingle(node.Attributes["duration"].Value);
            else
            {
                _duration = 0f;
                foreach (KeyValuePair<int, Interpolable> pair in _interpolables)
                {
                    KeyValuePair<float, Keyframe> last = pair.Value.keyframes.LastOrDefault();
                    if (_duration < last.Key)
                        _duration = last.Key;
                }
                if (Mathf.Approximately(_duration, 0f))
                    _duration = 10f;
            }
            _blockLength = node.Attributes["blockLength"] != null ? XmlConvert.ToSingle(node.Attributes["blockLength"].Value) : 10f;
            _divisions = node.Attributes["divisions"] != null ? XmlConvert.ToInt32(node.Attributes["divisions"].Value) : 10;
            Time.timeScale = node.Attributes["timeScale"] != null ? XmlConvert.ToSingle(node.Attributes["timeScale"].Value) : 1f;
            _blockLengthInputField.text = _blockLength.ToString();
            _divisionsInputField.text = _divisions.ToString();
            _speedInputField.text = Time.timeScale.ToString("0.#####");

            if (ConfigAutoplay.Value == Autoplay.Yes)
            {
                Stop();
                Play();
            }
            else if (ConfigAutoplay.Value == Autoplay.No)
            {
                Stop();
            }
            else
            {
                // A scene card restores the pose of whatever frame it was saved at, and interpolation is
                // skipped while paused, so without this the scene sits on one frame and the cursor on another.
                UpdateCursor();
                Interpolate(true);
                Interpolate(false);
            }
        }

        private void LoadSingle(string path)
        {
            List<KeyValuePair<int, ObjectCtrlInfo>> dic = new SortedDictionary<int, ObjectCtrlInfo>(Studio.Studio.Instance.dicObjectCtrl).ToList();
            XmlDocument document = new XmlDocument();
            try
            {
                document.Load(path);
                ReadInterpolableTree(document.FirstChild, dic, _selectedOCI);
#if KOIKATSU || SUNSHINE
                string docGUID = document.FirstChild.Attributes?["GUID"]?.InnerText;
                int docGr = document.FirstChild.ReadInt("animationGroup");
                int docCa = document.FirstChild.ReadInt("animationCategory");
                int docNo = document.FirstChild.ReadInt("animationNo");
                OCIChar character = _selectedOCI as OCIChar;
                StudioResolveInfo resolveInfo = UniversalAutoResolver.GetStudioResolveInfos(docGUID, docNo, false).FirstOrDefault(x => x.Group == docGr && x.Category == docCa);
                if (character != null)
                {
                    character.LoadAnime(docGr, docCa, resolveInfo != null ? resolveInfo.LocalSlot : docNo);
                }
#else           //AI&HS2 Studio use original ID(management number) for animation zipmods by default
                OCIChar character = _selectedOCI as OCIChar;
                if (character != null)
                {
                    character.LoadAnime(document.FirstChild.ReadInt("animationGroup"),
                            document.FirstChild.ReadInt("animationCategory"),
                            document.FirstChild.ReadInt("animationNo"));
                }
#endif
            }
            catch (Exception e)
            {
                Logger.LogError("Could not load data for OCI.\n" + document.FirstChild + "\n" + e);
            }
            UpdateInterpolablesView();
        }

        private void SaveSingle(string path)
        {
            using (XmlTextWriter writer = new XmlTextWriter(path, Encoding.UTF8))
            {
                List<KeyValuePair<int, ObjectCtrlInfo>> dic = new SortedDictionary<int, ObjectCtrlInfo>(Studio.Studio.Instance.dicObjectCtrl).ToList();
                writer.WriteStartElement("root");

                OCIChar character = _selectedOCI as OCIChar;

                if (character != null)
                {
#if KOIKATSU || SUNSHINE
                    OICharInfo.AnimeInfo info = character.oiCharInfo.animeInfo;
                    StudioResolveInfo resolveInfo = UniversalAutoResolver.GetStudioResolveInfos(info.no, false).FirstOrDefault(x => x.Group == info.group && x.Category == info.category);
                    writer.WriteAttributeString("GUID", info.no >= UniversalAutoResolver.BaseSlotID && resolveInfo != null ? resolveInfo.GUID : "");
                    writer.WriteValue("animationGroup", info.group);
                    writer.WriteValue("animationCategory", info.category);
                    writer.WriteValue("animationNo", info.no >= UniversalAutoResolver.BaseSlotID && resolveInfo != null ? resolveInfo.Slot : info.no);
#else           //AI&HS2 Studio use original ID(management number) for animation zipmods by default
                    OICharInfo.AnimeInfo info = character.oiCharInfo.animeInfo;
                    writer.WriteValue("animationCategory", info.category);
                    writer.WriteValue("animationGroup", info.group);
                    writer.WriteValue("animationNo", info.no);
#endif
                }

                foreach (INode node in _interpolablesTree.tree)
                    WriteInterpolableTree(node, writer, dic, leafNode => leafNode.obj.oci == _selectedOCI);
                writer.WriteEndElement();
            }
        }

        private void ReadInterpolableTree(XmlNode groupNode, List<KeyValuePair<int, ObjectCtrlInfo>> dic, ObjectCtrlInfo overrideOci = null, GroupNode<InterpolableGroup> group = null)
        {
            foreach (XmlNode interpolableNode in groupNode.ChildNodes)
            {
                switch (interpolableNode.Name)
                {
                    case "interpolable":
                        ReadInterpolable(interpolableNode, dic, overrideOci, group);
                        break;
                    case "interpolableGroup":
                        string groupName = interpolableNode.Attributes["name"].Value;
                        GroupNode<InterpolableGroup> newGroup = _interpolablesTree.AddGroup(new InterpolableGroup { name = groupName }, group);
                        ReadInterpolableTree(interpolableNode, dic, overrideOci, newGroup);
                        break;
                }
            }
        }

        private void WriteInterpolableTree(INode interpolableNode, XmlTextWriter writer, List<KeyValuePair<int, ObjectCtrlInfo>> dic, Func<LeafNode<Interpolable>, bool> predicate = null)
        {
            switch (interpolableNode.type)
            {
                case INodeType.Leaf:
                    LeafNode<Interpolable> leafNode = (LeafNode<Interpolable>)interpolableNode;
                    if (predicate == null || predicate(leafNode))
                        WriteInterpolable(leafNode.obj, writer, dic);
                    break;
                case INodeType.Group:
                    GroupNode<InterpolableGroup> group = (GroupNode<InterpolableGroup>)interpolableNode;
                    bool shouldWriteGroup = true;
                    if (predicate != null)
                        shouldWriteGroup = _interpolablesTree.Any(group, predicate);
                    if (shouldWriteGroup)
                    {
                        writer.WriteStartElement("interpolableGroup");
                        writer.WriteAttributeString("name", group.obj.name);

                        foreach (INode child in group.children)
                            WriteInterpolableTree(child, writer, dic, predicate);

                        writer.WriteEndElement();
                    }
                    break;
            }
        }

        private void ReadInterpolable(XmlNode interpolableNode, List<KeyValuePair<int, ObjectCtrlInfo>> dic, ObjectCtrlInfo overrideOci = null, GroupNode<InterpolableGroup> group = null)
        {
            bool added = false;
            Interpolable interpolable = null;
            try
            {
                if (interpolableNode.Name == "interpolable")
                {
                    string ownerId = interpolableNode.Attributes["owner"].Value;
                    ObjectCtrlInfo oci = null;
                    if (overrideOci != null)
                        oci = overrideOci;
                    else if (interpolableNode.Attributes["objectIndex"] != null)
                    {
                        int objectIndex = XmlConvert.ToInt32(interpolableNode.Attributes["objectIndex"].Value);
                        if (objectIndex >= dic.Count)
                            return;
                        oci = dic[objectIndex].Value;
                    }

                    string id = interpolableNode.Attributes["id"].Value;
                    InterpolableModel model = _interpolableModelsList.Find(i => i.owner == ownerId && i.id == id);
                    if (model == null)
                    {
                        Logger.LogMessage("[Loop] Load skipped: unknown interpolable model owner=" + ownerId + " id=" + id);
                        return;
                    }
                    if (model.readParameterFromXml != null)
                        interpolable = new Interpolable(oci, model.readParameterFromXml(oci, interpolableNode), model);
                    else
                        interpolable = new Interpolable(oci, model);

                    interpolable.enabled = interpolableNode.Attributes["enabled"] == null || XmlConvert.ToBoolean(interpolableNode.Attributes["enabled"].Value);

                    if (interpolableNode.Attributes["bgColorR"] != null)
                    {
                        interpolable.color = new Color(
                                XmlConvert.ToSingle(interpolableNode.Attributes["bgColorR"].Value),
                                XmlConvert.ToSingle(interpolableNode.Attributes["bgColorG"].Value),
                                XmlConvert.ToSingle(interpolableNode.Attributes["bgColorB"].Value)
                        );
                    }

                    if (interpolableNode.Attributes["alias"] != null)
                        interpolable.alias = interpolableNode.Attributes["alias"].Value;

                    if (interpolableNode.Attributes["tag"] != null)
                        interpolable.SetTagsFromString(interpolableNode.Attributes["tag"].Value ?? "");
                    // legacy single-track loopScale ignored; scales are per-tag in tagScales

                    int hash = interpolable.GetHashCode();
                    if (_interpolables.ContainsKey(hash) == false)
                    {
                        _interpolables.Add(hash, interpolable);
                        _interpolablesTree.AddLeaf(interpolable, group);
                        added = true;
                    }
                    else
                    {
                        // Reuse existing leaf (same model hash); still load keyframes into it
                        interpolable = _interpolables[hash];
                        LoopLogDebug("Load: reusing existing interpolable hash for id=" + interpolable.id);
                    }

                    foreach (XmlNode keyframeNode in interpolableNode.ChildNodes)
                    {
                        if (keyframeNode.Name != "keyframe")
                            continue;
                        float time = XmlConvert.ToSingle(keyframeNode.Attributes["time"].Value);
                        object value = interpolable.ReadValueFromXml(keyframeNode);
                        List<UnityEngine.Keyframe> curveKeys = new List<UnityEngine.Keyframe>();
                        foreach (XmlNode curveKeyNode in keyframeNode.ChildNodes)
                        {
                            if (curveKeyNode.Name != "curveKeyframe")
                                continue;
                            UnityEngine.Keyframe curveKey = new UnityEngine.Keyframe(
                                    XmlConvert.ToSingle(curveKeyNode.Attributes["time"].Value),
                                    XmlConvert.ToSingle(curveKeyNode.Attributes["value"].Value),
                                    XmlConvert.ToSingle(curveKeyNode.Attributes["inTangent"].Value),
                                    XmlConvert.ToSingle(curveKeyNode.Attributes["outTangent"].Value));
                            curveKeys.Add(curveKey);
                        }

                        AnimationCurve curve = curveKeys.Count == 0
                            ? AnimationCurve.Linear(0f, 0f, 1f, 1f)
                            : new AnimationCurve(curveKeys.ToArray());

                        Keyframe loadedKeyframe = new Keyframe(value, interpolable, curve);
                        XmlAttribute bakedAttr = keyframeNode.Attributes["baked"];
                        if (bakedAttr != null)
                            loadedKeyframe.baked = XmlConvert.ToBoolean(bakedAttr.Value);
                        XmlAttribute bakedTagAttr = keyframeNode.Attributes["bakedTag"];
                        if (bakedTagAttr != null)
                            loadedKeyframe.bakedTag = bakedTagAttr.Value;

                        if (interpolable.keyframes.ContainsKey(time))
                            interpolable.keyframes.Remove(time);
                        interpolable.keyframes.Add(time, loadedKeyframe);
                    }

                    if (interpolable.IsLoopConfigTrack())
                        LoopLog("Loaded loop config id=" + interpolable.id + " keyframes=" + interpolable.keyframes.Count);
                }
            }
            catch (Exception e)
            {
                Logger.LogError("Couldn't load interpolable with the following XML:\n" + interpolableNode.OuterXml + "\n" + e);
                if (added)
                    RemoveInterpolable(interpolable);
            }
        }

        private void WriteInterpolable(Interpolable interpolable, XmlTextWriter writer, List<KeyValuePair<int, ObjectCtrlInfo>> dic)
        {
            if (interpolable.keyframes.Count == 0)
                return;
            using (StringWriter stream = new StringWriter())
            {
                using (XmlTextWriter localWriter = new XmlTextWriter(stream))
                {
                    try
                    {
                        int objectIndex = -1;
                        if (interpolable.oci != null)
                        {
                            objectIndex = dic.FindIndex(e => e.Value == interpolable.oci);
                            if (objectIndex == -1)
                                return;
                        }

                        localWriter.WriteStartElement("interpolable");
                        localWriter.WriteAttributeString("enabled", XmlConvert.ToString(interpolable.enabled));
                        localWriter.WriteAttributeString("owner", interpolable.owner);
                        if (objectIndex != -1)
                            localWriter.WriteAttributeString("objectIndex", XmlConvert.ToString(objectIndex));
                        localWriter.WriteAttributeString("id", interpolable.id);

                        if (interpolable.writeParameterToXml != null)
                            interpolable.writeParameterToXml(interpolable.oci, localWriter, interpolable.parameter);
                        localWriter.WriteAttributeString("bgColorR", XmlConvert.ToString(interpolable.color.r));
                        localWriter.WriteAttributeString("bgColorG", XmlConvert.ToString(interpolable.color.g));
                        localWriter.WriteAttributeString("bgColorB", XmlConvert.ToString(interpolable.color.b));

                        localWriter.WriteAttributeString("alias", interpolable.alias);
                        localWriter.WriteAttributeString("tag", Interpolable.FormatTagList(interpolable.tags));

                        foreach (KeyValuePair<float, Keyframe> keyframePair in interpolable.keyframes)
                        {
                            localWriter.WriteStartElement("keyframe");
                            localWriter.WriteAttributeString("time", XmlConvert.ToString(keyframePair.Key));
                            if (keyframePair.Value.baked)
                            {
                                localWriter.WriteAttributeString("baked", "true");
                                if (string.IsNullOrEmpty(keyframePair.Value.bakedTag) == false)
                                    localWriter.WriteAttributeString("bakedTag", keyframePair.Value.bakedTag);
                            }

                            interpolable.WriteValueToXml(localWriter, keyframePair.Value.value);
                            foreach (UnityEngine.Keyframe curveKey in keyframePair.Value.curve.keys)
                            {
                                localWriter.WriteStartElement("curveKeyframe");
                                localWriter.WriteAttributeString("time", XmlConvert.ToString(curveKey.time));
                                localWriter.WriteAttributeString("value", XmlConvert.ToString(curveKey.value));
                                localWriter.WriteAttributeString("inTangent", XmlConvert.ToString(curveKey.inTangent));
                                localWriter.WriteAttributeString("outTangent", XmlConvert.ToString(curveKey.outTangent));
                                localWriter.WriteEndElement();
                            }

                            localWriter.WriteEndElement();
                        }

                        localWriter.WriteEndElement();
                    }
                    catch (Exception e)
                    {
                        Logger.LogError("Couldn't save interpolable with the following value:\n" + interpolable + "\n" + e);
                        return;
                    }
                }
                string raw = stream.ToString();
                if (interpolable.IsLoopConfigTrack())
                    LoopLogDebug("Saved loop config track id=" + interpolable.id + " keyframes=" + interpolable.keyframes.Count + " xmlLen=" + raw.Length);
                writer.WriteRaw(raw);
            }
        }

        private void OnDuplicate(ObjectCtrlInfo source, ObjectCtrlInfo destination)
        {
            this.ExecuteDelayed2(() =>
            {
                List<KeyValuePair<int, ObjectCtrlInfo>> dic = new SortedDictionary<int, ObjectCtrlInfo>(Studio.Studio.Instance.dicObjectCtrl).ToList();

                using (StringWriter stream = new StringWriter())
                {
                    using (XmlTextWriter writer = new XmlTextWriter(stream))
                    {
                        writer.WriteStartElement("root");

                        foreach (INode node in _interpolablesTree.tree)
                            WriteInterpolableTree(node, writer, dic, leafNode => leafNode.obj.oci == source);

                        writer.WriteEndElement();
                    }

                    try
                    {
                        XmlDocument document = new XmlDocument();
                        document.LoadXml(stream.ToString());

                        ReadInterpolableTree(document.FirstChild, dic, destination);
                    }
                    catch (Exception e)
                    {
                        Logger.LogError("Could not duplicate data for OCI.\n" + stream + "\n" + e);
                    }

                }
            }, 20);
        }
        #endregion

        #region Patches
#if HONEYSELECT
        [HarmonyPatch(typeof(Expression), "Start")]
#elif KOIKATSU
        [HarmonyPatch(typeof(Expression), "Initialize")]
#endif
        private static class Expression_Start_Patches
        {
            private static void Prefix(Expression __instance)
            {
                _self._allExpressions.Add(__instance);
            }
        }

        [HarmonyPatch(typeof(Expression), "OnDestroy")]
        private static class Expression_OnDestroy_Patches
        {
            private static void Prefix(Expression __instance)
            {
                _self._allExpressions.Remove(__instance);
            }
        }

        [HarmonyPatch(typeof(Expression), "LateUpdate"), HarmonyBefore("com.joan6694.illusionplugins.nodesconstraints")]
        private static class Expression_LateUpdate_Patches
        {
            private static void Postfix()
            {
                _self._currentExpressionIndex++;
                if (_self._currentExpressionIndex == _self._totalActiveExpressions)
                    _self.PostLateUpdate();
            }
        }

        [HarmonyPatch(typeof(Studio.Studio), "Duplicate")]
        private class Studio_Duplicate_Patches
        {
            public static void Postfix(Studio.Studio __instance)
            {
                foreach (KeyValuePair<int, int> pair in SceneInfo_Import_Patches._newToOldKeys)
                {
                    ObjectCtrlInfo source;
                    if (__instance.dicObjectCtrl.TryGetValue(pair.Value, out source) == false)
                        continue;
                    ObjectCtrlInfo destination;
                    if (__instance.dicObjectCtrl.TryGetValue(pair.Key, out destination) == false)
                        continue;
                    if (source is OCIChar && destination is OCIChar || source is OCIItem && destination is OCIItem)
                        _self.OnDuplicate(source, destination);
                }
            }
        }

        [HarmonyPatch(typeof(ObjectInfo), "Load", new[] { typeof(BinaryReader), typeof(Version), typeof(bool), typeof(bool) })]
        private static class ObjectInfo_Load_Patches
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                int count = 0;
                List<CodeInstruction> instructionsList = instructions.ToList();
                foreach (CodeInstruction inst in instructionsList)
                {
                    yield return inst;
                    if (count != 2 && inst.ToString().Contains("ReadInt32"))
                    {
                        ++count;
                        if (count == 2)
                        {
                            yield return new CodeInstruction(OpCodes.Ldarg_0);
                            yield return new CodeInstruction(OpCodes.Call, typeof(ObjectInfo_Load_Patches).GetMethod(nameof(Injected), BindingFlags.NonPublic | BindingFlags.Static));
                        }
                    }
                }
            }

            private static int Injected(int originalIndex, ObjectInfo __instance)
            {
                SceneInfo_Import_Patches._newToOldKeys.Add(__instance.dicKey, originalIndex);
                return originalIndex; //Doing this so other transpilers can use this value if they want
            }
        }

        [HarmonyPatch(typeof(SceneInfo), "Import", new[] { typeof(BinaryReader), typeof(Version) })]
        private static class SceneInfo_Import_Patches //This is here because I fucked up the save format making it impossible to import scenes correctly
        {
            internal static readonly Dictionary<int, int> _newToOldKeys = new Dictionary<int, int>();

            private static void Prefix()
            {
                _newToOldKeys.Clear();
            }
        }
        
        [HarmonyPatch(typeof(Studio.Studio), "InitScene", typeof(bool))]
        private static class Studio_InitScene_Patches
        {
            private static void Postfix()
            {
                _self.SceneLoad(null, new XmlDocument().CreateElement("root"));
            }
        }

        private static void OnGuideClick()
        {
            var manager = GuideObjectManager.Instance;
            GuideObject go = manager.selectObject;

            if (go == null || !Input.GetKey(KeyCode.LeftAlt))
                return;

            var interpolables = _self._interpolables.Where(i => i.Value.parameter is GuideObject g && g == go).Select( pair => pair.Value ).ToArray();

            if (interpolables.Length <= 0)
                return;

            int select = 0;

            if(interpolables.Length > 1)
            {
                //If there is a mode selected in the studio, select that interpolation.
                string keyword = null;

                switch(manager.mode)
                {
                    case 0:
                        keyword = "Position";
                        break;

                    case 1:
                        keyword = "Rotation";
                        break;

                    case 2:
                        keyword = "Scale";
                        break;
                }

                if( keyword != null )
                {
                    for( int i = 0; i < interpolables.Length; ++i )
                        if( interpolables[i].name.Contains(keyword) )
                        {
                            select = i;
                            break;
                        }
                }
            }

            _self.HighlightInterpolable(interpolables[select]);
        }

        [HarmonyPatch(typeof(GuideSelect), nameof(GuideSelect.OnPointerClick), new[] { typeof(PointerEventData) })]
        private static class GuideSelect_OnPointerClick_Patches
        {
            private static void Postfix() => OnGuideClick();
        }

        [HarmonyPatch(typeof(GuideMove), nameof(GuideMove.OnPointerDown), new[] { typeof(PointerEventData) })]
        private static class GuideMove_OnPointerDown_Patches
        {
            private static void Postfix() => OnGuideClick();
        }

        [HarmonyPatch(typeof(GuideRotation), nameof(GuideRotation.OnPointerDown), new[] { typeof(PointerEventData) })]
        private static class GuideRotation_OnPointerDown_Patches
        {
            private static void Postfix() => OnGuideClick();
        }

        [HarmonyPatch(typeof(GuideScale), nameof(GuideScale.OnPointerDown), new[] { typeof(PointerEventData) })]
        private static class GuideScale_OnPointerDown_Patches
        {
            private static void Postfix() => OnGuideClick();
        }

        private static class OCI_OnDelete_Patches
        {
#if IPA
            public static void ManualPatch(HarmonyInstance harmony)
#elif BEPINEX
            public static void ManualPatch(Harmony harmony)
#endif
            {
                IEnumerable<Type> ociTypes = Assembly.GetAssembly(typeof(ObjectCtrlInfo)).GetTypes().Where(myType => myType.IsClass && !myType.IsAbstract && myType.IsSubclassOf(typeof(ObjectCtrlInfo)));

                foreach (Type t in ociTypes)
                {
                    try
                    {
                        harmony.Patch(t.GetMethod("OnDelete", AccessTools.all), new HarmonyMethod(typeof(OCI_OnDelete_Patches).GetMethod(nameof(Prefix), BindingFlags.NonPublic | BindingFlags.Static)));
                    }
                    catch (Exception e)
                    {
                        Logger.LogWarning("Could not patch OnDelete of type " + t.Name + "\n" + e);
                    }
                }
            }

            private static void Prefix(object __instance)
            {
                ObjectCtrlInfo oci = __instance as ObjectCtrlInfo;
                if (oci != null)
                    _self.RemoveInterpolables(_self._interpolables.Where(i => i.Value.oci == oci).Select(i => i.Value).ToList());
            }
        }

        [HarmonyPatch(typeof(WorkspaceCtrl), nameof(WorkspaceCtrl.OnClickDelete))]
        internal static class WorkspaceCtrl_OnClickDelete_Patches
        {
            private static bool Prefix()
            {
                // Prevent people from deleting objects in studio workspace by accident while timeline window is in focus
                if (Input.GetKey(KeyCode.Delete))
                    return !_self._ui.gameObject.activeSelf;
                return true;
            }
        }

#if KOIKATSU
        [HarmonyPatch(typeof(ShortcutKeyCtrl), "Update")]
        private static class ShortcutKeyCtrl_Update_Patches
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                List<CodeInstruction> instructionList = instructions.ToList();
                for (int i = 0; i < instructionList.Count; i++)
                {
                    CodeInstruction instruction = instructionList[i];
                    if (i != 0 && instruction.opcode == OpCodes.Call && instructionList[i - 1].opcode == OpCodes.Ldc_I4_S && (sbyte)instructionList[i - 1].operand == 99)
                        yield return new CodeInstruction(OpCodes.Call, typeof(ShortcutKeyCtrl_Update_Patches).GetMethod(nameof(PreventKeyIfCtrl), BindingFlags.NonPublic | BindingFlags.Static));
                    else
                        yield return instruction;
                }
            }

            private static bool PreventKeyIfCtrl(KeyCode key)
            {
                return Input.GetKey(KeyCode.LeftControl) == false && Input.GetKeyDown(key);
            }
        }
#endif
        #endregion
    }
}
