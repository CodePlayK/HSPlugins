// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System;
using System.Globalization;
using System.Xml;
using KKAPI.Utilities;
using Studio;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// Timeline tracks.
    ///
    /// They belong to no object: the emitter's id is the parameter. They key the goo that is open in the window.
    /// The buttons (pour, squirt, burst, strings, clear, freeze) are always offered; a slider only while it is picked
    /// with its O button in the window, as MaterialEditor does it. Tracks that are made stay whatever is picked. Up to 0.4.0 they belonged to the source and were listed only while
    /// exactly that was selected; those tracks still play, but are not offered any more.
    ///
    /// Switches and triggers hold their key's value until the next key: a value gliding from 0 to 1 would fire
    /// halfway between the keys instead of on the key.
    /// </summary>
    internal static class GooInterpolables
    {
        public const string Owner = "StringGoo";
        public static int Count;

        // sliders picked with their O button: "track id|emitter id" (-1 for all goo); not saved, as in MaterialEditor
        public static readonly System.Collections.Generic.HashSet<string> Picks = new System.Collections.Generic.HashSet<string>();
        // a track a K button is making: offered for that moment, or Timeline would not make it
        public static string Making;

        public static bool Picked(string id, int em) => Picks.Count > 0 && Picks.Contains(Lay.J(id, "|", Lay.I(em)));

        public static void Pick(string id, int em, bool on)
        {
            if (on) Picks.Add(id + "|" + em); else Picks.Remove(id + "|" + em);
        }

        private static bool Offered(string id, bool always, int em) => always || Making == id || Picked(id, em);

        // the built-in look's sliders: id, label, field (the first four had tracks before 0.4.5)
        public static readonly string[][] LookTracks =
        {
            new[] { "opacity", "不透明度", "不透明度" }, new[] { "look_AlphaHead", "粗部不透明度", "AlphaHead" }, new[] { "look_AlphaTail", "细部不透明度", "AlphaTail" },
            new[] { "look_Fresnel", "边缘不透明度", "Fresnel" }, new[] { "shade", "明暗", "Shade" }, new[] { "look_DepthRelief", "堆叠明暗", "DepthRelief" },
            new[] { "spec", "高光", "Spec" }, new[] { "look_SpecSize", "高光大小", "SpecSize" }, new[] { "look_Relief", "立体感", "立体感" },
            new[] { "look_Light", "场景光照", "Light" }, new[] { "line", "轮廓", "LineAlpha" }, new[] { "look_LineWidth", "描边宽度", "LineWidth" },
            new[] { "look_EdgeSoft", "边缘柔和度", "EdgeSoft" }, new[] { "look_Iso", "胖瘦（反向）", "Iso" }, new[] { "look_MergeRange", "融合深度", "MergeRange" },
            new[] { "look_Clarity", "内部透明", "Clarity" }, new[] { "look_Rim", "亮边", "Rim" }, new[] { "look_RimWidth", "亮边宽度", "RimWidth" },
            new[] { "look_Glint", "闪点", "Glint" }, new[] { "look_GlintSize", "闪点大小", "GlintSize" }, new[] { "look_Shine", "细粘液亮芯", "光泽" }, new[] { "look_Glow", "光晕", "光晕" }, new[] { "look_GlowWidth", "光晕宽度", "GlowWidth" }, new[] { "look_Contour", "外轮廓暗线", "外轮廓暗线" },
            new[] { "look_Bias", "表面重叠", "Bias" }, new[] { "look_FieldScale", "细节", "FieldScale" },
        };

        /// <summary>The track of a look slider, by its field.</summary>
        public static string LookTrack(string field)
        {
            foreach (var l in LookTracks) if (l[2] == field) return l[0];
            return null;
        }

        public static void RegisterAll()
        {
            if (!TimelineCompatibility.IsTimelineAvailable())
            {
                GooPlugin.Log.LogWarning("Timeline not installed - the goo cannot be keyed.");
                return;
            }
            int n = 0;
            // what is keyed most comes first
            n += Of("g_Emitting", "倾倒 开/关", true, e => e.P[(int)Pm.Emitting], (e, v) => e.P[(int)Pm.Emitting] = v, true);
            n += Of("g_squirt", "喷出", true, e => e.Squirt.Value, (e, v) => e.Squirt.Value = v, true);
            n += Of("g_burst", "爆射", true, e => e.Burst.Value, (e, v) => e.Burst.Value = v, true);
            n += Of("g_fburst", "消散爆射", true, e => e.FadeBurst.Value, (e, v) => e.FadeBurst.Value = v, true);
            n += Of("g_foam", "生成气泡", true, e => e.Foam.Value, (e, v) => e.Foam.Value = v, true);
            n += Of("g_calm", "平静水面", true, e => e.Calm.Value, (e, v) => e.Calm.Value = v, true);
            n += Of("g_between", "两端拉丝", true, e => e.Between.Value, (e, v) => e.Between.Value = v, true);
            n += Of("g_clear", "清空此源", true, e => e.Clear.Value, (e, v) => e.Clear.Value = v, true);
            n += Global("clearall", "全部清空", true, s => s.ClearAll.Value, (s, v) => s.ClearAll.Value = v, true);
            n += Global("freeze", "冻结", true, s => s.Frozen ? 1f : 0f, (s, v) => s.Frozen = v > 0.5f, true);
            // each source's own look (0.5.0); Detail stays one for all goo
            foreach (var l in LookTracks)
            {
                var f = typeof(GooLook).GetField(l[2]);
                if (l[2] != "FieldScale") n += Of("gl_" + l[2], "外观：" + l[1], false, e => (float)f.GetValue(e.Look), (e, v) => f.SetValue(e.Look, v));
            }
            n += Of("g_clearfade", "清空渐隐时长", false, e => e.ClearFade, (e, v) => e.ClearFade = v);
            n += Of("g_maxblobs", "最大液滴数", false, e => e.MaxBlobs, (e, v) => e.MaxBlobs = Mathf.Clamp(Mathf.RoundToInt(v), 200, StrandSolver.HardMax));
            // the look of all goo, as before 0.5.0: old scenes' tracks set every source
            foreach (var l in LookTracks)
            {
                var f = typeof(GooLook).GetField(l[2]);
                if (l[2] == "FieldScale") n += Global(l[0], l[1], false, s => (float)f.GetValue(s.Look), (s, v) => f.SetValue(s.Look, v));
                else n += Global(l[0], l[1] + "（全部粘液）", false, s => (float)f.GetValue(s.Look), (s, v) => s.SetLookAll(f, v));
            }
            n += Global("simspeed", "粘液速度", false, s => s.SimSpeed, (s, v) => s.SimSpeed = v);
            n += Global("floory", "地板高度", false, s => s.FloorY, (s, v) => s.FloorY = v);
            n += Global("clearfade", "清空渐隐时长（全部粘液）", false, s => s.ClearFade, (s, v) => { s.ClearFade = v; foreach (var e in s.Emitters) e.ClearFade = v; });

            foreach (var d in Params.All)
            {
                int i = (int)d.Id;
                if (d.Id != Pm.Emitting && d.Id != Pm.Kind) n += Of("g_" + d.Key, d.Group + ": " + d.Label, d.Toggle, e => e.P[i], (e, v) => e.P[i] = v);
            }
            // where the goo comes from and runs to, on its item
            foreach (var w in new[] { "src", "sec" })
            {
                string at = w == "src" ? "源头" : "另一端";
                System.Func<Emitter, Place> pl = e => w == "src" ? e.Src : e.Second;
                n += Of(w + "_ox", at + "：偏移 X", false, e => pl(e).Offset.x, (e, v) => pl(e).Offset.x = v);
                n += Of(w + "_oy", at + "：偏移 Y", false, e => pl(e).Offset.y, (e, v) => pl(e).Offset.y = v);
                n += Of(w + "_oz", at + "：偏移 Z", false, e => pl(e).Offset.z, (e, v) => pl(e).Offset.z = v);
                n += Of(w + "_pitch", at + "：俯仰对准", false, e => pl(e).Pitch, (e, v) => pl(e).Pitch = v);
                n += Of(w + "_yaw", at + "：左右对准", false, e => pl(e).Yaw, (e, v) => pl(e).Yaw = v);
            }

            n += Trig("squirt", "喷出", e => e.Squirt);
            n += Trig("burst", "爆射", e => e.Burst);
            n += Trig("fburst", "消散爆射", e => e.FadeBurst);
            n += Trig("foam", "生成气泡", e => e.Foam);
            n += Trig("calm", "平静水面", e => e.Calm);
            n += Trig("between", "两端拉丝", e => e.Between);
            n += Trig("clear", "Clear", e => e.Clear);

            foreach (var d in Params.All)
            {
                int i = (int)d.Id;
                if (d.Id == Pm.Kind) continue;
                n += One("p_" + d.Key, d.Group + ": " + d.Label, d.Toggle, e => e.P[i], (e, v) => e.P[i] = v);
            }
            // two-point strings (0.8.0): the pair's id is the parameter; values as the window shows them (cm)
            n += Pair("pr_on", "启用", true, p => p.On ? 1f : 0f, (p, v) => { bool on = v > 0.5f; if (on && !p.On) p.JoinAll = true; p.On = on; });
            n += Pair("pr_strings", "丝线", true, p => p.Strings, (p, v) => p.Strings = Mathf.Clamp(Mathf.RoundToInt(v), 1, GooPair.Most));
            n += Pair("pr_snaps", "断裂距离 (cm)", false, p => p.SnapsAt * 100f, (p, v) => p.SnapsAt = Mathf.Max(0.001f, v / 100f));
            n += Pair("pr_forms", "形成距离 (cm)", false, p => p.FormsAt * 100f, (p, v) => p.FormsAt = Mathf.Max(0f, v / 100f));
            n += Pair("pr_thick", "粗细", false, p => p.Thick, (p, v) => p.Thick = Mathf.Max(0.01f, v));
            n += Pair("pr_spread", "展开宽度 (cm)", false, p => p.Spread * 100f, (p, v) => p.Spread = Mathf.Max(0f, v / 100f));
            n += Pair("pr_through", "穿透表面", true, p => p.Through ? 1f : 0f, (p, v) => p.Through = v > 0.5f);
            // 0.19.0: strings without physics
            n += Pair("pr_still", "无物理", true, p => p.Still ? 1f : 0f, (p, v) => p.Still = v > 0.5f);
            n += Pair("pr_bend", "下垂量", false, p => p.Bend, (p, v) => p.Bend = v);
            n += Pair("pr_swing", "摆动", false, p => p.Swing, (p, v) => p.Swing = Mathf.Max(0f, v));
            Count = n;
            GooPlugin.Log.LogInfo("Registered " + n + " goo interpolables with Timeline.");
        }

        /// <summary>The two-point string a new track is for: the one open in the window.</summary>
        private static GooPair PairTarget()
        {
            var s = GooSystem.Instance;
            var p = GooWindow.SelectedPair;
            return s != null && p != null && s.Pairs.List.Contains(p) ? p : null;
        }

        private static GooPair PairById(int id) => GooSystem.Instance != null ? GooSystem.Instance.Pairs.ById(id) : null;

        /// <summary>A track of one two-point string, offered while it is open and the slider is picked with O.</summary>
        private static int Pair(string id, string name, bool hold, Func<GooPair, float> get, Action<GooPair, float> set)
        {
            try
            {
                TimelineCompatibility.AddInterpolableModelDynamic<float, int>(
                    owner: Owner,
                    id: id,
                    name: "粘液拉丝：" + name,
                    interpolateBefore: (oci, pid, left, right, f) =>
                    {
                        var p = PairById(pid);
                        if (p != null) set(p, hold ? (f >= 1f ? right : left) : Mathf.LerpUnclamped(left, right, f));
                    },
                    interpolateAfter: null,
                    isCompatibleWithTarget: oci => { var t = PairTarget(); return t != null && Offered(id, false, t.Id); },
                    getValue: (oci, pid) => { var p = PairById(pid); return p != null ? get(p) : 0f; },
                    readValueFromXml: (pid, node) => ReadFloat(node),
                    writeValueToXml: (pid, w, v) => w.WriteAttributeString("value", v.ToString(CultureInfo.InvariantCulture)),
                    getParameter: oci => PairTarget()?.Id ?? -1,
                    readParameterFromXml: (oci, node) => ReadInt(node, "pair"),
                    writeParameterToXml: (oci, w, pid) => w.WriteAttributeString("pair", pid.ToString(CultureInfo.InvariantCulture)),
                    // a scene's pairs come back a few frames after it: their keys must not be lost meanwhile
                    checkIntegrity: (oci, pid, left, right) => true,
                    useOciInHash: false,
                    getFinalName: (label, oci, pid) => { var p = PairById(pid); return p != null ? label + "（" + p.Name + "）" : label; },
                    shouldShow: (oci, pid) => true);
                return 1;
            }
            catch (Exception e)
            {
                GooPlugin.Log.LogError("Could not register '" + id + "': " + e.Message);
                return 0;
            }
        }

        private static int Trig(string id, string name, Func<Emitter, Trigger> t)
            => One(id, "! " + name, true, e => t(e).Value, (e, v) => t(e).Value = v);

        private static int Global(string id, string name, bool hold, Func<GooSystem, float> get, Action<GooSystem, float> set, bool always = false)
        {
            try
            {
                TimelineCompatibility.AddInterpolableModelStatic<float, object>(
                    owner: Owner,
                    id: id,
                    parameter: null,
                    name: "粘液：" + name,
                    interpolateBefore: (oci, p, left, right, f) => set(GooSystem.Instance, hold ? (f >= 1f ? right : left) : Mathf.LerpUnclamped(left, right, f)),
                    interpolateAfter: null,
                    isCompatibleWithTarget: oci => Offered(id, always, -1),
                    getValue: (oci, p) => get(GooSystem.Instance),
                    readValueFromXml: (p, node) => ReadFloat(node),
                    writeValueToXml: (p, w, v) => w.WriteAttributeString("value", v.ToString(CultureInfo.InvariantCulture)),
                    useOciInHash: false);
                return 1;
            }
            catch (Exception e)
            {
                GooPlugin.Log.LogError("Could not register '" + id + "': " + e.Message);
                return 0;
            }
        }

        /// <summary>The goo a new track is for.</summary>
        private static Emitter Target()
        {
            var s = GooSystem.Instance;
            if (s == null) return null;
            var sel = GooWindow.Selected;
            return sel != null && s.Emitters.Contains(sel) ? sel : s.Emitters.Count > 0 ? s.Emitters[0] : null;
        }

        /// <summary>A track of one emitter that belongs to no object.</summary>
        private static int Of(string id, string name, bool hold, Func<Emitter, float> get, Action<Emitter, float> set, bool always = false)
        {
            try
            {
                TimelineCompatibility.AddInterpolableModelDynamic<float, int>(
                    owner: Owner,
                    id: id,
                    name: "粘液 " + name,
                    interpolateBefore: (oci, em, left, right, f) =>
                    {
                        var e = GooSystem.Instance.ById(em);
                        if (e != null) set(e, hold ? (f >= 1f ? right : left) : Mathf.LerpUnclamped(left, right, f));
                    },
                    interpolateAfter: null,
                    isCompatibleWithTarget: oci => { var t = Target(); return t != null && Offered(id, always, t.Id); },
                    getValue: (oci, em) =>
                    {
                        var e = GooSystem.Instance.ById(em);
                        return e != null ? get(e) : 0f;
                    },
                    readValueFromXml: (em, node) => ReadFloat(node),
                    writeValueToXml: (em, w, v) => w.WriteAttributeString("value", v.ToString(CultureInfo.InvariantCulture)),
                    getParameter: oci => Target()?.Id ?? -1,
                    readParameterFromXml: (oci, node) => ReadInt(node),
                    writeParameterToXml: (oci, w, em) => w.WriteAttributeString("emitter", em.ToString(CultureInfo.InvariantCulture)),
                    checkIntegrity: (oci, em, left, right) => true,
                    useOciInHash: false,
                    getFinalName: (label, oci, em) =>
                    {
                        var e = GooSystem.Instance.ById(em);
                        return e != null && GooSystem.Instance.Emitters.Count > 1 ? label + "（" + e.Name + "）" : label;
                    },
                    shouldShow: (oci, em) => true);
                return 1;
            }
            catch (Exception e)
            {
                GooPlugin.Log.LogError("Could not register '" + id + "': " + e.Message);
                return 0;
            }
        }

        private static int One(string id, string name, bool hold, Func<Emitter, float> get, Action<Emitter, float> set)
        {
            try
            {
                TimelineCompatibility.AddInterpolableModelDynamic<float, int>(
                    owner: Owner,
                    id: id,
                    name: "粘液 " + name,
                    interpolateBefore: (oci, em, left, right, f) =>
                    {
                        var e = Find(oci, em);
                        if (e != null) set(e, hold ? (f >= 1f ? right : left) : Mathf.LerpUnclamped(left, right, f));
                    },
                    interpolateAfter: null,
                    isCompatibleWithTarget: oci => false,       // only for scenes that have them
                    getValue: (oci, em) =>
                    {
                        var e = Find(oci, em);
                        return e != null ? get(e) : 0f;
                    },
                    readValueFromXml: (em, node) => ReadFloat(node),
                    writeValueToXml: (em, w, v) => w.WriteAttributeString("value", v.ToString(CultureInfo.InvariantCulture)),
                    getParameter: oci => On(oci)?.Id ?? -1,
                    readParameterFromXml: (oci, node) => ReadInt(node),
                    writeParameterToXml: (oci, w, em) => w.WriteAttributeString("emitter", em.ToString(CultureInfo.InvariantCulture)),
                    // an emitter restored a few frames after the scene must not lose its keys meanwhile
                    checkIntegrity: (oci, em, left, right) => true,
                    useOciInHash: true,
                    getFinalName: (label, oci, em) =>
                    {
                        var e = GooSystem.Instance.ById(em);
                        return e != null && GooSystem.Instance.Emitters.Count > 1 ? label + "（" + e.Name + "）" : label;
                    },
                    shouldShow: (oci, em) => Find(oci, em) != null);
                return 1;
            }
            catch (Exception e)
            {
                GooPlugin.Log.LogError("Could not register '" + id + "': " + e.Message);
                return 0;
            }
        }

        /// <summary>The emitter a new curve is for: the one open in the window if it is on this item, else the first that is.</summary>
        private static Emitter On(ObjectCtrlInfo oci)
        {
            int key = Place.KeyOf(oci);
            if (key < 0) return null;
            var sel = GooWindow.Selected;
            if (sel != null && sel.Src.Key == key) return sel;
            foreach (var e in GooSystem.Instance.Emitters) if (e.Src.Key == key) return e;
            return null;
        }

        /// <summary>By id, if it is on this item: an imported emitter may have got another id, then the item tells which.</summary>
        private static Emitter Find(ObjectCtrlInfo oci, int id)
        {
            var e = GooSystem.Instance.ById(id);
            return e != null && e.Src.Key == Place.KeyOf(oci) ? e : On(oci);
        }

        private static float ReadFloat(XmlNode node)
        {
            float f;
            return float.TryParse(node?.Attributes?["value"]?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out f) ? f : 0f;
        }

        private static int ReadInt(XmlNode node, string attr = "emitter")
        {
            int i;
            return int.TryParse(node?.Attributes?[attr]?.Value, out i) ? i : -1;
        }
    }
}
