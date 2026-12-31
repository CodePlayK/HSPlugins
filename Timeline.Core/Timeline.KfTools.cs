using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UILib;
using UnityEngine;
using UnityEngine.UI;

namespace Timeline
{
    // Keyframe 窗口「编辑关键帧值」+ 关键帧撤销/重做 + 快捷键
    // （从 ShalltyUtils 迁入的内置实现，不依赖第三方插件）
    public partial class Timeline
    {
        #region 值编辑 UI

        private InputField _kfEditValueField;
        private Text _kfEditValueLabel;
        private Button _kfEditSetButton;
        private readonly List<Button> _kfEditToolButtons = new List<Button>();

        private static RectTransform KfMakeRow(Transform parent, string name, float height)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, height);
            LayoutElement le = go.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            le.flexibleWidth = 1f;
            return rt;
        }

        private Button KfPlaceRowButton(Transform row, string name, string text, ref float x, float width)
        {
            Button b = UIUtility.CreateButton(name, row, text);
            RectTransform rt = (RectTransform)b.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(width, 0f);
            rt.anchoredPosition = new Vector2(x, 0f);
            x += width + 4f;
            return b;
        }

        /// <summary>在 Keyframe 窗口的 Main Fields 列里建立「编辑值」两行控件。</summary>
        private void KfEditBuildUI(Transform mainFields)
        {
            if (mainFields == null)
                return;

            Transform useCurrent = mainFields.Find("Use Current");
            int insertAt = useCurrent != null ? useCurrent.GetSiblingIndex() + 1 : mainFields.childCount;

            // Value 展示块原本占 120 像素，压到 50 给编辑行腾位置
            Transform valueTf = mainFields.Find("Value");
            if (valueTf != null)
            {
                LayoutElement vle = valueTf.GetComponent<LayoutElement>();
                if (vle != null)
                {
                    vle.preferredHeight = 50f;
                    vle.minHeight = 50f;
                }
                Transform vlabel = valueTf.Find("Label");
                if (vlabel != null)
                {
                    RectTransform lrt = (RectTransform)vlabel;
                    lrt.sizeDelta = new Vector2(lrt.sizeDelta.x, 22f);
                }
                Transform vbg = valueTf.Find("Background");
                if (vbg != null)
                {
                    RectTransform brt = (RectTransform)vbg;
                    brt.offsetMax = new Vector2(brt.offsetMax.x, -22f);
                }
            }

            // 第一行：Edit Value | 输入框 | Set
            RectTransform row1 = KfMakeRow(mainFields, "Kf Value Edit", 24f);
            row1.SetSiblingIndex(insertAt++);

            _kfEditValueLabel = UIUtility.CreateText("KfEditValueLabel", row1, XuaSafe("Edit Value"));
            GrpEdStyleText(_kfEditValueLabel, 11, UiTextSub);
            RectTransform lrt2 = (RectTransform)_kfEditValueLabel.transform;
            lrt2.anchorMin = new Vector2(0f, 0f);
            lrt2.anchorMax = new Vector2(0f, 1f);
            lrt2.pivot = new Vector2(0f, 0.5f);
            lrt2.sizeDelta = new Vector2(64f, 0f);
            lrt2.anchoredPosition = Vector2.zero;

            _kfEditValueField = UIUtility.CreateInputField("KfEditValueField", row1, "x, y, z");
            if (_kfEditValueField != null)
            {
                RectTransform irt = (RectTransform)_kfEditValueField.transform;
                irt.anchorMin = new Vector2(0f, 0f);
                irt.anchorMax = new Vector2(1f, 1f);
                irt.offsetMin = new Vector2(66f, 1f);
                irt.offsetMax = new Vector2(-46f, -1f);
                _kfEditValueField.caretWidth = 2;
            }

            _kfEditSetButton = UIUtility.CreateButton("KfEditValueSet", row1, XuaSafe("Set"));
            RectTransform srt = (RectTransform)_kfEditSetButton.transform;
            srt.anchorMin = new Vector2(1f, 0f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.pivot = new Vector2(1f, 0.5f);
            srt.sizeDelta = new Vector2(42f, 0f);
            srt.anchoredPosition = Vector2.zero;
            _kfEditSetButton.onClick.AddListener(() => KfEditApplyValue(0));

            // 第二行：− | + | Current | Keyframe | Default
            RectTransform row2 = KfMakeRow(mainFields, "Kf Value Tools", 24f);
            row2.SetSiblingIndex(insertAt);

            float x = 0f;
            Button sub = KfPlaceRowButton(row2, "KfEditSub", XuaSafe("−"), ref x, 26f);
            Button add = KfPlaceRowButton(row2, "KfEditAdd", XuaSafe("+"), ref x, 26f);
            Button cur = KfPlaceRowButton(row2, "KfEditCur", XuaSafe("Current"), ref x, 56f);
            Button kf = KfPlaceRowButton(row2, "KfEditKf", XuaSafe("Keyframe"), ref x, 66f);
            Button def = KfPlaceRowButton(row2, "KfEditDef", XuaSafe("Default"), ref x, 58f);

            sub.onClick.AddListener(() => KfEditApplyValue(2));
            add.onClick.AddListener(() => KfEditApplyValue(1));
            cur.onClick.AddListener(() => KfEditFillFrom(0));
            kf.onClick.AddListener(() => KfEditFillFrom(1));
            def.onClick.AddListener(() => KfEditFillFrom(2));

            _kfEditToolButtons.Clear();
            _kfEditToolButtons.Add(sub);
            _kfEditToolButtons.Add(add);
            _kfEditToolButtons.Add(cur);
            _kfEditToolButtons.Add(kf);
            _kfEditToolButtons.Add(def);
        }

        /// <summary>由主题层调用：给上面新建的控件套上 Loop 组那套外观。</summary>
        private void ThmStyleKfEditUI()
        {
            if (_kfEditValueField != null)
                ThmStyleInputField(_kfEditValueField);
            ThmStyleButton(_kfEditSetButton, BtnPrimary, 11);
            for (int i = 0; i < _kfEditToolButtons.Count; i++)
                ThmStyleButton(_kfEditToolButtons[i], BtnNormal, i < 2 ? 13 : 11);
        }

        #endregion

        #region 值的字符串互转

        private static string KfValueToString(object v)
        {
            if (v == null)
                return "";
            if (v is string s)
                return s;
            if (v is bool b)
                return b ? "true" : "false";
            if (v is int i)
                return i.ToString(CultureInfo.InvariantCulture);
            if (v is float f)
                return f.ToString("0.######", CultureInfo.InvariantCulture);
            if (v is double d)
                return d.ToString("0.######", CultureInfo.InvariantCulture);
            if (v is Vector2 v2)
                return string.Format(CultureInfo.InvariantCulture, "x: {0:0.###}, y: {1:0.###}", v2.x, v2.y);
            if (v is Vector3 v3)
                return string.Format(CultureInfo.InvariantCulture, "x: {0:0.###}, y: {1:0.###}, z: {2:0.###}", v3.x, v3.y, v3.z);
            if (v is Vector4 v4)
                return string.Format(CultureInfo.InvariantCulture, "x: {0:0.###}, y: {1:0.###}, z: {2:0.###}, w: {3:0.###}", v4.x, v4.y, v4.z, v4.w);
            if (v is Color c)
                return string.Format(CultureInfo.InvariantCulture, "r: {0:0.###}, g: {1:0.###}, b: {2:0.###}, a: {3:0.###}", c.r, c.g, c.b, c.a);
            if (v is Quaternion q)
                return string.Format(CultureInfo.InvariantCulture, "x: {0:0.###}, y: {1:0.###}, z: {2:0.###}, w: {3:0.###}", q.x, q.y, q.z, q.w);
            return v.ToString();
        }

        private static float[] KfParseFloats(string s, int count)
        {
            string cleaned = Regex.Replace(s, "[A-Za-z]+\\s*:", " ");
            string[] parts = cleaned.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < count)
                return null;
            float[] values = new float[count];
            for (int i = 0; i < count; i++)
            {
                if (float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) == false)
                    return null;
            }
            return values;
        }

        private static bool KfTryParseValue(string s, object reference, out object result)
        {
            result = null;
            if (reference == null || s == null)
                return false;
            s = s.Trim();
            if (s.Length == 0)
                return false;
            Type t = reference.GetType();
            if (t == typeof(string))
            {
                result = s;
                return true;
            }
            if (t == typeof(bool))
            {
                string low = s.ToLowerInvariant();
                if (low == "1" || low == "on" || low == "yes")
                {
                    result = true;
                    return true;
                }
                if (low == "0" || low == "off" || low == "no")
                {
                    result = false;
                    return true;
                }
                if (bool.TryParse(s, out bool b))
                {
                    result = b;
                    return true;
                }
                return false;
            }
            if (t == typeof(int))
            {
                if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float fi) == false)
                    return false;
                result = (int)Math.Round(fi);
                return true;
            }
            if (t == typeof(float))
            {
                if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float ff) == false)
                    return false;
                result = ff;
                return true;
            }
            if (t == typeof(double))
            {
                if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double dd) == false)
                    return false;
                result = dd;
                return true;
            }
            float[] f;
            if (t == typeof(Vector2))
            {
                f = KfParseFloats(s, 2);
                if (f == null)
                    return false;
                result = new Vector2(f[0], f[1]);
                return true;
            }
            if (t == typeof(Vector3))
            {
                f = KfParseFloats(s, 3);
                if (f == null)
                    return false;
                result = new Vector3(f[0], f[1], f[2]);
                return true;
            }
            if (t == typeof(Vector4))
            {
                f = KfParseFloats(s, 4);
                if (f == null)
                    return false;
                result = new Vector4(f[0], f[1], f[2], f[3]);
                return true;
            }
            if (t == typeof(Color))
            {
                f = KfParseFloats(s, 4);
                if (f == null)
                    return false;
                result = new Color(f[0], f[1], f[2], f[3]);
                return true;
            }
            if (t == typeof(Quaternion))
            {
                f = KfParseFloats(s, 4);
                if (f == null)
                    return false;
                result = new Quaternion(f[0], f[1], f[2], f[3]);
                return true;
            }
            return false;
        }

        /// <summary>current ± delta（类型与 current 一致）。</summary>
        private static object KfCombineValue(object current, object delta, bool subtract)
        {
            if (current == null || delta == null)
                return current;
            float sign = subtract ? -1f : 1f;
            if (current is int ci && delta is int di)
                return ci + (subtract ? -di : di);
            if (current is float cf && delta is float df)
                return cf + sign * df;
            if (current is double cd && delta is double dd)
                return cd + sign * dd;
            if (current is Vector2 v2 && delta is Vector2 d2)
                return v2 + sign * d2;
            if (current is Vector3 v3 && delta is Vector3 d3)
                return v3 + sign * d3;
            if (current is Vector4 v4 && delta is Vector4 d4)
                return v4 + sign * d4;
            if (current is Color cc && delta is Color dc)
                return cc + sign * dc;
            if (current is Quaternion cq && delta is Quaternion dq)
                return subtract ? cq * Quaternion.Inverse(dq) : cq * dq;
            return current;
        }

        private static object KfDefaultValue(object reference)
        {
            if (reference == null)
                return null;
            Type t = reference.GetType();
            if (t == typeof(bool))
                return false;
            if (t == typeof(int))
                return 0;
            if (t == typeof(float))
                return 0f;
            if (t == typeof(double))
                return 0d;
            if (t == typeof(string))
                return "";
            if (t == typeof(Vector2))
                return Vector2.zero;
            if (t == typeof(Vector3))
                return Vector3.zero;
            if (t == typeof(Vector4))
                return Vector4.zero;
            if (t == typeof(Color))
                return Color.black;
            if (t == typeof(Quaternion))
                return Quaternion.identity;
            return reference;
        }

        #endregion

        #region 值编辑逻辑

        /// <summary>0 = Set，1 = 加，2 = 减（针对所有选中关键帧）。</summary>
        private void KfEditApplyValue(int mode)
        {
            if (_selectedKeyframes.Count == 0 || _kfEditValueField == null)
                return;
            object reference = _selectedKeyframes[0].Value.value;
            if (reference == null)
            {
                ShowToast("Value edit: selected keyframe has no value");
                return;
            }
            string input = _kfEditValueField.text;
            if (KfTryParseValue(input, reference, out object parsed) == false)
            {
                ShowToast("Invalid " + reference.GetType().Name + " value: " + input);
                return;
            }

            KfUndoEntry undo = KfUndoBegin(_selectedKeyframes.Select(k => k.Value.parent), _selectedKeyframes.Select(k => k.Value));
            try
            {
                foreach (KeyValuePair<float, Keyframe> pair in _selectedKeyframes)
                {
                    if (mode == 0)
                        pair.Value.value = parsed;
                    else
                        pair.Value.value = KfCombineValue(pair.Value.value, parsed, mode == 2);
                }
            }
            catch (Exception e)
            {
                Logger.LogError("[Timeline] Value edit failed: " + e);
            }
            KfUndoFinish(undo, mode == 0 ? "Set keyframe value" : (mode == 1 ? "Add to keyframe value" : "Subtract from keyframe value"));
            UpdateKeyframeValueText();
            UpdateGrid();
        }

        /// <summary>把当前值 / 关键帧值 / 默认值填进输入框（0 = 当前，1 = 关键帧，2 = 默认）。</summary>
        private void KfEditFillFrom(int source)
        {
            if (_selectedKeyframes.Count == 0 || _kfEditValueField == null)
                return;
            Keyframe keyframe = _selectedKeyframes[0].Value;
            object v;
            try
            {
                if (source == 0)
                    v = keyframe.parent.GetValue();
                else if (source == 1)
                    v = keyframe.value;
                else
                    v = KfDefaultValue(keyframe.value);
            }
            catch (Exception e)
            {
                Logger.LogWarning("[Timeline] Couldn't read value for edit field: " + e.Message);
                return;
            }
            _kfEditValueField.text = KfValueToString(v);
        }

        private void KfEditSyncField(object v)
        {
            if (_kfEditValueField == null)
                return;
            if (_kfEditValueField.isFocused)   // 正在输入时不覆盖用户文本
                return;
            _kfEditValueField.text = v == null ? "" : KfValueToString(v);
        }

        #endregion

        #region 撤销 / 重做

        private sealed class KfUndoEntry
        {
            public string label;
            public int seq;
            public List<Interpolable> parents;
            public List<Keyframe> valueTargets;
            public Dictionary<Interpolable, List<KeyValuePair<float, Keyframe>>> before;
            public Dictionary<Interpolable, List<KeyValuePair<float, Keyframe>>> after;
            public Dictionary<Keyframe, object> valuesBefore;
            public Dictionary<Keyframe, object> valuesAfter;
        }

        private readonly List<KfUndoEntry> _kfUndoStack = new List<KfUndoEntry>();
        private readonly List<KfUndoEntry> _kfRedoStack = new List<KfUndoEntry>();
        private const int KfUndoLimit = 100;
        private bool _kfUndoSuspended;
        private int _kfUndoBatchDepth;
        private KfUndoEntry _kfUndoBatchEntry;
        private int _kfUndoSeq;

        private static Dictionary<Interpolable, List<KeyValuePair<float, Keyframe>>> KfSnapshot(IEnumerable<Interpolable> parents)
        {
            Dictionary<Interpolable, List<KeyValuePair<float, Keyframe>>> snap = new Dictionary<Interpolable, List<KeyValuePair<float, Keyframe>>>();
            if (parents != null)
            {
                foreach (Interpolable p in parents)
                {
                    if (p == null || snap.ContainsKey(p))
                        continue;
                    snap[p] = new List<KeyValuePair<float, Keyframe>>(p.keyframes);
                }
            }
            return snap;
        }

        private static Dictionary<Keyframe, object> KfCaptureValues(IEnumerable<Keyframe> keyframes)
        {
            Dictionary<Keyframe, object> values = new Dictionary<Keyframe, object>();
            if (keyframes != null)
            {
                foreach (Keyframe k in keyframes)
                {
                    if (k != null && values.ContainsKey(k) == false)
                        values[k] = k.value;
                }
            }
            return values;
        }

        private KfUndoEntry KfUndoCapture(IEnumerable<Interpolable> parents, IEnumerable<Keyframe> valueTargets)
        {
            KfUndoEntry e = new KfUndoEntry();
            e.seq = ++_kfUndoSeq;
            e.parents = parents == null ? new List<Interpolable>() : parents.Where(p => p != null).Distinct().ToList();
            e.valueTargets = valueTargets == null ? new List<Keyframe>() : valueTargets.Where(k => k != null).Distinct().ToList();
            e.before = KfSnapshot(e.parents);
            e.valuesBefore = e.valueTargets.Count > 0 ? KfCaptureValues(e.valueTargets) : null;
            return e;
        }

        /// <summary>开始记录一次操作前的状态；在批量操作内部或撤销/重做期间返回 null（不单独入栈）。</summary>
        private KfUndoEntry KfUndoBegin(IEnumerable<Interpolable> parents, IEnumerable<Keyframe> valueTargets = null)
        {
            if (_kfUndoSuspended || _kfUndoBatchDepth > 0)
                return null;
            return KfUndoCapture(parents, valueTargets);
        }

        /// <summary>结束记录：采集操作后的状态并压入撤销栈。</summary>
        private void KfUndoFinish(KfUndoEntry e, string label)
        {
            if (e == null || _kfUndoSuspended || _kfUndoBatchDepth > 0)
                return;
            KfUndoFinishEntry(e, label);
        }

        private void KfUndoFinishEntry(KfUndoEntry e, string label)
        {
            e.label = label;
            e.after = KfSnapshot(e.parents);
            if (e.valueTargets.Count > 0)
                e.valuesAfter = KfCaptureValues(e.valueTargets);
            _kfUndoStack.Add(e);
            if (_kfUndoStack.Count > KfUndoLimit)
                _kfUndoStack.RemoveAt(0);
            _kfRedoStack.Clear();
        }

        /// <summary>把接下来的一串子操作合并成一条撤销记录（期间的子记录不入栈）。</summary>
        private void KfUndoBatchBegin(IEnumerable<Interpolable> parents, IEnumerable<Keyframe> valueTargets = null)
        {
            if (_kfUndoSuspended)
                return;
            if (_kfUndoBatchDepth++ > 0)
                return;
            _kfUndoBatchEntry = KfUndoCapture(parents, valueTargets);
        }

        private void KfUndoBatchEnd(string label)
        {
            if (_kfUndoSuspended)
                return;
            if (_kfUndoBatchDepth == 0)
                return;
            if (--_kfUndoBatchDepth > 0)
                return;
            KfUndoEntry e = _kfUndoBatchEntry;
            _kfUndoBatchEntry = null;
            if (e != null)
                KfUndoFinishEntry(e, label);
        }

        private void KfDropEmptyTrack(Interpolable interpolable)
        {
            _interpolables.Remove(interpolable.GetHashCode());
            _interpolablesTree.RemoveLeaf(interpolable);
            _selectedInterpolables.Remove(interpolable);
            _selectedKeyframes.RemoveAll(k => k.Value != null && k.Value.parent == interpolable);
        }

        private void KfUndoApply(KfUndoEntry e, bool undo)
        {
            _kfUndoSuspended = true;
            try
            {
                Dictionary<Interpolable, List<KeyValuePair<float, Keyframe>>> snap = undo ? e.before : e.after;
                if (snap != null)
                {
                    foreach (KeyValuePair<Interpolable, List<KeyValuePair<float, Keyframe>>> kv in snap)
                    {
                        Interpolable p = kv.Key;
                        if (p == null)
                            continue;
                        if (_interpolables.ContainsKey(p.GetHashCode()) == false)
                        {
                            // 之前因为关键帧被删空而移出列表的轨道，撤销时放回来
                            _interpolables.Add(p.GetHashCode(), p);
                            if (_interpolablesTree.GetLeafNode(p) == null)
                                _interpolablesTree.AddLeaf(p);
                        }
                        p.keyframes.Clear();
                        if (kv.Value != null)
                        {
                            foreach (KeyValuePair<float, Keyframe> pair in kv.Value)
                                p.keyframes.Add(pair.Key, pair.Value);
                        }
                        if (p.keyframes.Count == 0)
                            KfDropEmptyTrack(p);
                    }
                }

                Dictionary<Keyframe, object> values = undo ? e.valuesBefore : e.valuesAfter;
                if (values != null)
                {
                    foreach (KeyValuePair<Keyframe, object> kv in values)
                    {
                        if (kv.Key != null)
                            kv.Key.value = kv.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("[Timeline] Undo/redo failed: " + ex);
            }
            finally
            {
                _kfUndoSuspended = false;
            }

            // 修复选中集合：去掉已经不存在的关键帧，并把时间同步为最新
            _selectedKeyframes.RemoveAll(k => k.Value == null || k.Value.parent == null || k.Value.parent.keyframes.IndexOfValue(k.Value) < 0);
            for (int i = 0; i < _selectedKeyframes.Count; i++)
            {
                Keyframe kf = _selectedKeyframes[i].Value;
                int idx = kf.parent.keyframes.IndexOfValue(kf);
                float t = idx >= 0 ? kf.parent.keyframes.Keys[idx] : 0f;
                _selectedKeyframes[i] = new KeyValuePair<float, Keyframe>(t, kf);
            }

            UpdateInterpolablesView();
            UpdateGrid();
            UpdateKeyframeWindow(false);
            ShowToast((undo ? "Undo: " : "Redo: ") + e.label);
        }

        private void KfUndo()
        {
            if (_kfUndoStack.Count == 0)
                return;
            KfUndoEntry e = _kfUndoStack[_kfUndoStack.Count - 1];
            _kfUndoStack.RemoveAt(_kfUndoStack.Count - 1);
            _kfRedoStack.Add(e);
            KfUndoApply(e, true);
        }

        private void KfRedo()
        {
            if (_kfRedoStack.Count == 0)
                return;
            KfUndoEntry e = _kfRedoStack[_kfRedoStack.Count - 1];
            _kfRedoStack.RemoveAt(_kfRedoStack.Count - 1);
            _kfUndoStack.Add(e);
            KfUndoApply(e, false);
        }

        #endregion

        #region 快捷键

        private void KfHotkeyAddKeyframe()
        {
            if (_selectedInterpolables.Count == 0)
                return;
            float time = _playbackTime % _duration;
            if (time == 0f && _playbackTime == _duration)
                time = _duration;
            List<Interpolable> targets = _selectedInterpolables.ToList();
            KfUndoBatchBegin(targets);
            foreach (Interpolable interpolable in targets)
                TryAddKeyframe(interpolable, time);
            KfUndoBatchEnd("Add keyframes");
            UpdateGrid();
        }

        private void KfHotkeyRename()
        {
            if (_selectedInterpolables.Count == 0)
                return;
            InputField lastField = null;
            foreach (Interpolable interpolable in _selectedInterpolables.ToArray())
            {
                InterpolableDisplay display = _displayedInterpolables.Find(d => d.interpolable.obj == interpolable);
                if (display == null)
                    continue;
                InputField field = display.inputField;
                field.gameObject.SetActive(true);
                field.onEndEdit = new InputField.SubmitEvent();
                field.text = string.IsNullOrEmpty(interpolable.alias) ? interpolable.name : interpolable.alias;
                Interpolable target = interpolable;
                field.onEndEdit.AddListener(s =>
                {
                    target.alias = field.text.Trim();
                    field.gameObject.SetActive(false);
                    UpdateInterpolablesView();
                });
                lastField = field;
            }
            if (lastField != null)
            {
                lastField.ActivateInputField();
                lastField.Select();
            }
        }

        #endregion
    }
}
