using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using BepInEx.Configuration;
using UILib;

namespace Timeline
{
    // Loop Group subsystem: data model, marker multi-group support, persistence,
    // conflict prevention, keyframe-window group picker and the standalone editor window.
    public partial class Timeline
    {
        #region Loop Group Model

        internal sealed class LoopGroupDefinition
        {
            public int id;
            public string name = "";
            public bool enabled = true;
            public float scale = 1f;
            public string colorHex = ""; // empty = auto color from id
        }

        internal sealed class LoopMarkerRef
        {
            public Interpolable track;
            public float time;
            public Keyframe kf;
            public string kind; // "from" / "to" / "stat" / "end"
            public string TrackId { get { return track.id; } }
        }

        internal readonly List<LoopGroupDefinition> _loopGroups = new List<LoopGroupDefinition>();
        internal int _loopGroupSeq = 1;

        private static readonly System.Text.RegularExpressions.Regex GroupAliasRegex =
            new System.Text.RegularExpressions.Regex("^g[0-9]+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

        internal static bool IsGroupAlias(string s)
        {
            return string.IsNullOrEmpty(s) == false && GroupAliasRegex.IsMatch(s.Trim());
        }

        internal static string GroupAliasOf(int id)
        {
            return "g" + id.ToString(CultureInfo.InvariantCulture);
        }

        internal string GroupAlias(LoopGroupDefinition g)
        {
            return g != null ? GroupAliasOf(g.id) : "";
        }

        internal LoopGroupDefinition GetLoopGroup(int id)
        {
            foreach (LoopGroupDefinition g in _loopGroups)
            {
                if (g.id == id)
                    return g;
            }
            return null;
        }

        internal LoopGroupDefinition FindLoopGroupByName(string name)
        {
            string n = Interpolable.NormalizeTag(name);
            if (n.Length == 0)
                return null;
            foreach (LoopGroupDefinition g in _loopGroups)
            {
                if (Interpolable.NormalizeTag(g.name) == n)
                    return g;
            }
            return null;
        }

        internal LoopGroupDefinition FindLoopGroupByTagKey(string tagKey)
        {
            if (string.IsNullOrEmpty(tagKey))
                return null;
            tagKey = tagKey.Trim();
            if (IsGroupAlias(tagKey))
            {
                int id;
                if (int.TryParse(tagKey.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                    return GetLoopGroup(id);
                return null;
            }
            return FindLoopGroupByName(tagKey);
        }

        /// <summary>Display label for a tag key stored on tracks/markers (group alias or legacy name).</summary>
        internal string GetGroupDisplayName(string tagKey)
        {
            if (string.IsNullOrEmpty(tagKey))
                return "";
            tagKey = tagKey.Trim();
            if (IsGroupAlias(tagKey))
            {
                int id;
                if (int.TryParse(tagKey.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                {
                    LoopGroupDefinition g = GetLoopGroup(id);
                    return g != null ? g.name : "已删组#" + id;
                }
                return tagKey;
            }
            LoopGroupDefinition byName = FindLoopGroupByName(tagKey);
            return byName != null ? byName.name : tagKey + "(旧)";
        }

        internal string DescribeTagList(IList<string> tags)
        {
            if (tags == null || tags.Count == 0)
                return "";
            var parts = new List<string>();
            foreach (string t in tags)
            {
                string d = GetGroupDisplayName(t);
                if (d.Length > 0)
                    parts.Add(d);
            }
            return string.Join("|", parts.ToArray());
        }

        /// <summary>循环配置轨 (loop_from/to/stat/end) 上所有标记所属的循环组名, 用 | 分隔, 用于时间线轨道列表展示。</summary>
        internal string DescribeLoopConfigTrackGroups(Interpolable track)
        {
            if (track == null)
                return "";
            var names = new List<string>();
            foreach (KeyValuePair<float, Keyframe> kv in track.keyframes)
            {
                if (kv.Value == null)
                    continue;
                foreach (LoopGroupDefinition g in ResolveMarkerGroups(kv.Value.value))
                {
                    if (names.Contains(g.name) == false)
                        names.Add(g.name);
                }
            }
            return string.Join("|", names.ToArray());
        }

        internal Color GetLoopGroupColor(LoopGroupDefinition g)
        {
            if (g != null && string.IsNullOrEmpty(g.colorHex) == false)
            {
                Color c;
                if (ColorUtility.TryParseHtmlString(g.colorHex, out c))
                    return c;
            }
            int seed = g != null ? g.id : 0;
            float h = ((seed * 137) % 360) / 360f;
            return Color.HSVToRGB(h, 0.55f, 0.95f);
        }

        #endregion

        #region Loop Group CRUD

        internal LoopGroupDefinition CreateLoopGroup(string name, float scale)
        {
            var g = new LoopGroupDefinition();
            g.id = _loopGroupSeq++;
            g.name = MakeUniqueGroupName(string.IsNullOrEmpty(name) ? "loop" + g.id : name);
            g.scale = scale > 0f ? scale : 1f;
            _loopGroups.Add(g);
            LoopLog("Created loop group #" + g.id + " \"" + g.name + "\"");
            return g;
        }

        private string MakeUniqueGroupName(string name)
        {
            string baseName = name.Trim();
            if (baseName.Length == 0)
                baseName = "loop";
            if (FindLoopGroupByName(baseName) == null)
                return baseName;
            for (int i = 2; i < 1000; i++)
            {
                string candidate = baseName + i;
                if (FindLoopGroupByName(candidate) == null)
                    return candidate;
            }
            return baseName + "_" + UnityEngine.Random.Range(1000, 9999);
        }

        internal void RenameLoopGroup(LoopGroupDefinition g, string newName)
        {
            if (g == null)
                return;
            newName = newName.Trim();
            if (newName.Length == 0)
                return;
            LoopGroupDefinition clash = FindLoopGroupByName(newName);
            if (clash != null && clash != g)
            {
                ShowToast("重名循环组: " + newName);
                return;
            }
            g.name = newName;
        }

        /// <summary>Remove the group; strips its alias from track tags and marker keyframe values.</summary>
        internal void DeleteLoopGroup(LoopGroupDefinition g)
        {
            if (g == null)
                return;
            string alias = GroupAlias(g);
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                interp.RemoveTag(alias);
            }
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack() == false)
                    continue;
                List<float> times = interp.keyframes.Keys.ToList();
                foreach (float t in times)
                {
                    Keyframe kf = interp.keyframes[t];
                    kf.value = RemoveGroupFromMarkerValue(kf.value, g.id);
                }
            }
            _loopGroups.Remove(g);
            if (_grpEdSelectedId == g.id)
                _grpEdSelectedId = _loopGroups.Count > 0 ? _loopGroups[0].id : 0;
            LoopLog("Deleted loop group #" + g.id + " \"" + g.name + "\"");
        }

        internal bool GetLoopGroupEnabled(LoopGroupDefinition g)
        {
            return g != null && g.enabled;
        }

        internal List<Interpolable> GetGroupMembers(int gid)
        {
            string alias = GroupAliasOf(gid);
            var list = new List<Interpolable>();
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                if (interp.enabled && interp.HasTag(alias))
                    list.Add(interp);
            }
            return list;
        }

        internal int CountGroupMembersAll(int gid)
        {
            string alias = GroupAliasOf(gid);
            int n = 0;
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                if (interp.HasTag(alias))
                    n++;
            }
            return n;
        }

        internal void SetTrackGroup(Interpolable interp, LoopGroupDefinition g, bool member)
        {
            if (interp == null || g == null || interp.IsLoopConfigTrack())
                return;
            if (member)
                interp.AddTag(GroupAlias(g));
            else
                interp.RemoveTag(GroupAlias(g));
        }

        /// <summary>Replace plain group names on a track by their group aliases (manual Edit Tags support).</summary>
        internal void NormalizeLoopTagAliases(Interpolable interp)
        {
            if (interp == null || interp.IsLoopConfigTrack())
                return;
            var newTags = new List<string>();
            bool changed = false;
            foreach (string t in interp.tags)
            {
                if (IsGroupAlias(t))
                {
                    newTags.Add(t);
                    continue;
                }
                LoopGroupDefinition g = FindLoopGroupByName(t);
                if (g != null)
                {
                    string alias = GroupAlias(g);
                    if (newTags.Contains(alias) == false)
                        newTags.Add(alias);
                    changed = true;
                }
                else if (t.Trim().Length > 0)
                    newTags.Add(t.Trim());
            }
            if (changed)
                interp.SetTagsFromString(string.Join(",", newTags.ToArray()));
        }

        #endregion

        #region Marker Values (multi-group)

        internal static List<string> ParseMarkerValueTokens(object v)
        {
            var tokens = new List<string>();
            string s = v as string;
            if (string.IsNullOrEmpty(s))
                return tokens;
            foreach (string part in s.Split(new[] { ',', '，', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = part.Trim();
                if (t.Length > 0 && tokens.Contains(t) == false)
                    tokens.Add(t);
            }
            return tokens;
        }

        internal string MarkerValueForGroupIds(IEnumerable<int> ids)
        {
            var parts = new List<string>();
            foreach (int id in ids)
                parts.Add(GroupAliasOf(id));
            return string.Join(",", parts.ToArray());
        }

        internal List<LoopGroupDefinition> ResolveMarkerGroups(object v)
        {
            var result = new List<LoopGroupDefinition>();
            foreach (string token in ParseMarkerValueTokens(v))
            {
                LoopGroupDefinition g = FindLoopGroupByTagKey(token);
                if (g != null && result.Contains(g) == false)
                    result.Add(g);
            }
            return result;
        }

        internal string RemoveGroupFromMarkerValue(object v, int gid)
        {
            string alias = GroupAliasOf(gid);
            var kept = new List<string>();
            foreach (string token in ParseMarkerValueTokens(v))
            {
                if (string.Equals(token, alias, StringComparison.OrdinalIgnoreCase))
                    continue;
                kept.Add(token);
            }
            return string.Join(",", kept.ToArray());
        }

        internal string AddGroupToMarkerValue(object v, int gid)
        {
            string alias = GroupAliasOf(gid);
            var tokens = ParseMarkerValueTokens(v);
            if (tokens.Contains(alias))
                return v as string ?? "";
            tokens.Add(alias);
            return string.Join(",", tokens.ToArray());
        }

        /// <summary>Human readable value text for the keyframe window.</summary>
        internal string DescribeMarkerValueText(object v)
        {
            var groups = ResolveMarkerGroups(v);
            if (groups.Count == 0)
            {
                var raw = ParseMarkerValueTokens(v);
                if (raw.Count == 0)
                    return "(空)";
                return string.Join(",", raw.ToArray()) + " (组不存在)";
            }
            return string.Join(",", groups.Select(g => g.name).ToArray());
        }

        #endregion

        #region Marker Collection & Operations

        internal List<LoopMarkerRef> CollectGroupMarkers(int gid)
        {
            string alias = GroupAliasOf(gid);
            var list = new List<LoopMarkerRef>();
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack() == false)
                    continue;
                string kind = MarkerKindOf(interp.id);
                if (kind == null)
                    continue;
                foreach (KeyValuePair<float, Keyframe> kv in interp.keyframes)
                {
                    bool match = false;
                    foreach (string token in ParseMarkerValueTokens(kv.Value.value))
                    {
                        if (string.Equals(token, alias, StringComparison.OrdinalIgnoreCase))
                        {
                            match = true;
                            break;
                        }
                        LoopGroupDefinition g = FindLoopGroupByTagKey(token);
                        if (g != null && g.id == gid)
                        {
                            match = true;
                            break;
                        }
                    }
                    if (match == false)
                        continue;
                    var m = new LoopMarkerRef { track = interp, time = kv.Key, kf = kv.Value, kind = kind };
                    list.Add(m);
                }
            }
            list.Sort((a, b) => a.time.CompareTo(b.time));
            return list;
        }

        internal static string MarkerKindOf(string trackId)
        {
            if (trackId == LoopFromId) return "from";
            if (trackId == LoopToId) return "to";
            if (trackId == LoopStatId) return "stat";
            if (trackId == LoopEndId) return "end";
            return null;
        }

        internal static string MarkerKindLabel(string kind)
        {
            switch (kind)
            {
                case "from": return "起点";
                case "to": return "终点";
                case "stat": return "激活";
                case "end": return "结束";
                default: return kind;
            }
        }

        private static string KindTrackId(string kind)
        {
            switch (kind)
            {
                case "from": return LoopFromId;
                case "to": return LoopToId;
                case "stat": return LoopStatId;
                case "end": return LoopEndId;
                default: return null;
            }
        }

        private Interpolable FindOrCreateLoopMarkerTrack(string trackId)
        {
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.id == trackId)
                    return interp;
            }
            InterpolableModel model = _interpolableModelsList.Find(m => m.owner == _ownerId && m.id == trackId);
            if (model == null)
                return null;
            Interpolable created = AddInterpolable(model);
            if (created == null)
                return null;
            if (created.keyframes.Count == 0)
            {
                // Empty config tracks are dropped on save; keep it alive with a disabled marker at time 0.
                created.keyframes.Add(0f, new Keyframe("", created, AnimationCurve.Linear(0f, 0f, 1f, 1f)));
                UpdateGrid();
            }
            return created;
        }

        /// <summary>Place (or move, for from/to) this group's marker of the given kind at a time. Other groups sharing the marker keep theirs.</summary>
        internal bool PlaceLoopMarker(string kind, LoopGroupDefinition g, float time)
        {
            if (g == null)
                return false;
            string trackId = KindTrackId(kind);
            if (trackId == null)
                return false;
            Interpolable track = FindOrCreateLoopMarkerTrack(trackId);
            if (track == null)
            {
                ShowToast("无法创建 " + MarkerKindLabel(kind) + " 标记轨");
                return false;
            }
            if (time < 0f || time > _duration)
            {
                ShowToast("时间超出范围: " + time.ToString("0.###"));
                return false;
            }

            // from/to are unique per group: drop the existing one of this group
            if (kind == "from" || kind == "to")
            {
                List<float> drop = track.keyframes
                    .Where(kv => ResolveMarkerGroups(kv.Value.value).Any(x => x.id == g.id))
                    .Select(kv => kv.Key)
                    .ToList();
                foreach (float t in drop)
                    track.keyframes.Remove(t);
            }

            if (track.keyframes.ContainsKey(time))
            {
                Keyframe kf = track.keyframes[time];
                string newValue = AddGroupToMarkerValue(kf.value, g.id);
                kf.value = newValue;
            }
            else
            {
                Keyframe kf = new Keyframe(GroupAlias(g), track, AnimationCurve.Linear(0f, 0f, 1f, 1f));
                track.keyframes.Add(time, kf);
            }
            UpdateGrid();
            UpdateInterpolablesView();
            return true;
        }

        internal bool DeleteLoopMarker(LoopMarkerRef m)
        {
            if (m == null || m.track == null || m.kf == null)
                return false;
            if (m.track.keyframes.ContainsKey(m.time) && m.track.keyframes[m.time] == m.kf)
            {
                m.track.keyframes.Remove(m.time);
                UpdateGrid();
                return true;
            }
            return false;
        }

        #endregion

        #region Baked Frames Cleanup

        internal bool IsBakedInWindow(Keyframe kf, string tag, float start, float end, float time)
        {
            if (kf == null || kf.baked == false)
                return false;
            if (string.IsNullOrEmpty(tag) == false && kf.bakedTag != tag)
                return false;
            return time >= start - BakeTimeEpsilon && time <= end + BakeTimeEpsilon;
        }

        // 循环源区间 [from, to] 内的关键帧是循环内容本身, 烘焙不得覆盖, 清除烘焙也不得删除
        private static bool IsInLoopSourceRange(TagLoopRegion region, float time)
        {
            return region != null && region.valid && time >= region.from - BakeTimeEpsilon && time <= region.to + BakeTimeEpsilon;
        }

        /// <summary>统计某组在 [start,end] 内的烘焙帧数量 (循环源区间内的帧不计)。</summary>
        internal int CountBakedKeyframes(string tag, float start, float end)
        {
            if (string.IsNullOrEmpty(tag))
                return 0;
            TagLoopRegion region;
            BuildTagLoopRegions().TryGetValue(tag, out region);
            int count = 0;
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                foreach (KeyValuePair<float, Keyframe> kv in interp.keyframes)
                {
                    if (IsInLoopSourceRange(region, kv.Key))
                        continue;
                    if (IsBakedInWindow(kv.Value, tag, start, end, kv.Key))
                        count++;
                }
            }
            return count;
        }

        /// <summary>删除某组在 [start,end] 内的烘焙帧 (baked==true 且 bakedTag==tag; 循环源区间内的帧不删)。返回删除数量。</summary>
        internal int DeleteBakedKeyframes(string tag, float start, float end)
        {
            if (string.IsNullOrEmpty(tag))
                return 0;
            TagLoopRegion region;
            BuildTagLoopRegions().TryGetValue(tag, out region);
            var doomed = new List<KeyValuePair<Interpolable, float>>();
            foreach (Interpolable interp in _interpolables.Values.ToList())
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                foreach (KeyValuePair<float, Keyframe> kv in interp.keyframes)
                {
                    if (IsInLoopSourceRange(region, kv.Key))
                        continue;
                    if (IsBakedInWindow(kv.Value, tag, start, end, kv.Key))
                        doomed.Add(new KeyValuePair<Interpolable, float>(interp, kv.Key));
                }
            }
            if (doomed.Count == 0)
                return 0;

            int removed = 0;
            var removedKfs = new List<Keyframe>();
            var touchedTracks = new List<Interpolable>();
            foreach (KeyValuePair<Interpolable, float> d in doomed)
            {
                Interpolable track = d.Key;
                Keyframe kf;
                if (track.keyframes.TryGetValue(d.Value, out kf) == false)
                    continue;
                track.keyframes.Remove(d.Value);
                removedKfs.Add(kf);
                removed++;
                if (touchedTracks.Contains(track) == false)
                    touchedTracks.Add(track);
            }
            int selRemoved = _selectedKeyframes.RemoveAll(k => k.Value == null || removedKfs.Contains(k.Value));
            foreach (Interpolable track in touchedTracks)
            {
                if (track.keyframes.Count == 0)
                    RemoveInterpolable(track);
            }

            UpdateGrid();
            if (selRemoved > 0)
            {
                if (_selectedKeyframes.Count == 0)
                    CloseKeyframeWindow();
                else
                    UpdateKeyframeWindow(false);
            }
            UpdateInterpolablesView();
            LoopLog("Deleted " + removed + " baked keyframe(s) [" + tag + "] in [" + start.ToString("0.###") + "," + end.ToString("0.###") + "]");
            return removed;
        }

        #endregion

        #region Diagnostics & Conflict Prevention (D1-C / D2-A)

        /// <summary>Error list for a group. Non-empty with error=true markers means invalid config.</summary>
        internal void DiagnoseLoopGroup(LoopGroupDefinition g, List<string> errors, List<string> warnings)
        {
            List<LoopMarkerRef> markers = CollectGroupMarkers(g.id);
            int fc = markers.Count(m => m.kind == "from");
            int tc = markers.Count(m => m.kind == "to");
            int sc = markers.Count(m => m.kind == "stat");
            int ec = markers.Count(m => m.kind == "end");
            if (fc == 0) errors.Add("缺少 From 标记 (循环起点)");
            if (tc == 0) errors.Add("缺少 To 标记 (循环终点)");
            if (fc > 1) errors.Add("From 标记有 " + fc + " 个 (每组只允许一个, 请删除多余)");
            if (tc > 1) errors.Add("To 标记有 " + tc + " 个 (每组只允许一个, 请删除多余)");
            if (fc == 1 && tc == 1)
            {
                float f = markers.First(m => m.kind == "from").time;
                float t = markers.First(m => m.kind == "to").time;
                if (t <= f) errors.Add("To 时间必须大于 From 时间");
                else if (markers.Any(m => m.kind == "stat" && m.time >= f - 1e-4f && m.time <= t + 1e-4f))
                    warnings.Add("激活标记位于循环区间 [From~To] 内: 烘焙会跳过循环区间本身的帧");
            }
            if (sc == 0) errors.Add("缺少 Stat 标记 (从何时进入循环)");
            if (CountGroupMembersAll(g.id) == 0) errors.Add("没有业务轨加入该组");
            if (ec == 0) warnings.Add("无 End 标记: 将一直循环到时间轴末尾");

            string conflict = FindConflictForGroup(g, markers);
            if (conflict != null)
                errors.Add("冲突: " + conflict);
        }

        /// <summary>Activation windows [stat, end) of a group. Uses float.MaxValue for "until the end".</summary>
        internal List<KeyValuePair<float, float>> GetActivationWindows(List<LoopMarkerRef> markers)
        {
            var stats = markers.Where(m => m.kind == "stat").Select(m => m.time).OrderBy(t => t).ToList();
            var ends = markers.Where(m => m.kind == "end").Select(m => m.time).OrderBy(t => t).ToList();
            var windows = new List<KeyValuePair<float, float>>();
            foreach (float st in stats)
            {
                float en = float.MaxValue;
                foreach (float e in ends)
                {
                    if (e > st)
                    {
                        en = e;
                        break;
                    }
                }
                windows.Add(new KeyValuePair<float, float>(st, en));
            }
            return windows;
        }

        private static bool WindowsOverlap(List<KeyValuePair<float, float>> a, List<KeyValuePair<float, float>> b)
        {
            foreach (KeyValuePair<float, float> wa in a)
            {
                foreach (KeyValuePair<float, float> wb in b)
                {
                    // half-open overlap: [s, e)
                    if (wa.Key < wb.Value && wb.Key < wa.Value)
                        return true;
                }
            }
            return false;
        }

        private bool GroupsShareMembers(int gidA, int gidB)
        {
            string aliasA = GroupAliasOf(gidA);
            string aliasB = GroupAliasOf(gidB);
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                if (interp.HasTag(aliasA) && interp.HasTag(aliasB))
                    return true;
            }
            return false;
        }

        /// <summary>Two groups conflict when their activation windows overlap AND they share at least one member track.</summary>
        internal bool GroupsConflict(LoopGroupDefinition a, List<LoopMarkerRef> ma, LoopGroupDefinition b, List<LoopMarkerRef> mb)
        {
            if (a == null || b == null || a.id == b.id)
                return false;
            if (a.enabled == false || b.enabled == false)
                return false;
            if (GroupsShareMembers(a.id, b.id) == false)
                return false;
            return WindowsOverlap(GetActivationWindows(ma), GetActivationWindows(mb));
        }

        /// <summary>Conflict message of g vs all other enabled groups, or null.</summary>
        internal string FindConflictForGroup(LoopGroupDefinition g, List<LoopMarkerRef> markersOverride)
        {
            if (g == null || g.enabled == false)
                return null;
            List<LoopMarkerRef> mine = markersOverride ?? CollectGroupMarkers(g.id);
            foreach (LoopGroupDefinition other in _loopGroups)
            {
                if (other.id == g.id || other.enabled == false)
                    continue;
                if (GroupsConflict(g, mine, other, CollectGroupMarkers(other.id)))
                    return "与「" + other.name + "」的激活区间重叠且共用成员轨 (同一轨道不能同时循环)";
            }
            return null;
        }

        #endregion

        #region Sampling Core (multi-group markers)

        /// <summary>Rebuild loop regions keyed by group alias. Handles multi-group markers and legacy names.</summary>
        private Dictionary<string, TagLoopRegion> BuildTagLoopRegionsCore()
        {
            var regions = new Dictionary<string, TagLoopRegion>();
            var fromCount = new Dictionary<string, int>();
            var toCount = new Dictionary<string, int>();

            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.enabled == false || interp.IsLoopConfigTrack() == false)
                    continue;

                foreach (KeyValuePair<float, Keyframe> kv in interp.keyframes)
                {
                    foreach (LoopGroupDefinition g in ResolveMarkerGroups(kv.Value.value))
                    {
                        if (g.enabled == false)
                            continue;
                        string key = GroupAlias(g);
                        TagLoopRegion region;
                        if (regions.TryGetValue(key, out region) == false)
                        {
                            region = new TagLoopRegion();
                            regions.Add(key, region);
                        }
                        if (interp.id == LoopFromId)
                        {
                            region.from = kv.Key;
                            int c;
                            fromCount.TryGetValue(key, out c);
                            fromCount[key] = c + 1;
                        }
                        else if (interp.id == LoopToId)
                        {
                            region.to = kv.Key;
                            int c;
                            toCount.TryGetValue(key, out c);
                            toCount[key] = c + 1;
                        }
                        else if (interp.id == LoopStatId)
                        {
                            region.stats.Add(kv.Key);
                        }
                        else if (interp.id == LoopEndId)
                        {
                            region.ends.Add(kv.Key);
                        }
                    }
                }
            }

            var memberAliases = new HashSet<string>();
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                foreach (string t in interp.tags)
                {
                    string n = Interpolable.NormalizeTag(t);
                    if (n.Length > 0)
                        memberAliases.Add(n);
                }
            }

            foreach (KeyValuePair<string, TagLoopRegion> pair in regions)
            {
                string key = pair.Key;
                TagLoopRegion region = pair.Value;
                int fc = 0, tc = 0;
                fromCount.TryGetValue(key, out fc);
                toCount.TryGetValue(key, out tc);

                if (memberAliases.Contains(key) == false)
                {
                    region.valid = false;
                    region.error = "Group \"" + GetGroupDisplayName(key) + "\" has no member tracks (markers ignored).";
                    LoopLog(region.error);
                    continue;
                }
                if (fc > 1 || tc > 1)
                {
                    region.valid = false;
                    region.error = "Group \"" + GetGroupDisplayName(key) + "\" has multiple loop_from/loop_to markers (only one pair allowed).";
                    LoopLog(region.error);
                    continue;
                }
                if (fc == 0 || tc == 0)
                {
                    region.valid = false;
                    region.error = "Group \"" + GetGroupDisplayName(key) + "\" is missing loop_from or loop_to.";
                    LoopLogDebug(region.error);
                    continue;
                }
                if (region.to <= region.from)
                {
                    region.valid = false;
                    region.error = "Group \"" + GetGroupDisplayName(key) + "\" has invalid range (to <= from).";
                    LoopLog(region.error);
                    continue;
                }

                region.stats.Sort();
                region.ends.Sort();
                region.valid = true;
                BuildRegionScaleLut(region);
            }

            return regions;
        }

        #endregion

        #region Persistence

        internal void WriteLoopGroupsXml(XmlTextWriter writer)
        {
            writer.WriteStartElement("loopGroups");
            foreach (LoopGroupDefinition g in _loopGroups)
            {
                writer.WriteStartElement("group");
                writer.WriteAttributeString("id", XmlConvert.ToString(g.id));
                writer.WriteAttributeString("name", g.name ?? "");
                writer.WriteAttributeString("enabled", XmlConvert.ToString(g.enabled));
                writer.WriteAttributeString("scale", XmlConvert.ToString(g.scale <= 0f ? 1f : g.scale));
                if (string.IsNullOrEmpty(g.colorHex) == false)
                    writer.WriteAttributeString("color", g.colorHex);
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
        }

        /// <summary>Legacy block for old Timeline builds: tag name -> scale.</summary>
        internal void WriteLegacyTagScales(XmlTextWriter writer)
        {
            if (_tagLoopScales.Count == 0 && _loopGroups.Count == 0)
                return;
            writer.WriteStartElement("tagScales");
            var legacy = new Dictionary<string, float>(_tagLoopScales);
            foreach (LoopGroupDefinition g in _loopGroups)
            {
                string n = Interpolable.NormalizeTag(g.name);
                if (n.Length > 0 && legacy.ContainsKey(n) == false)
                    legacy[n] = g.scale <= 0f ? 1f : g.scale;
            }
            foreach (KeyValuePair<string, float> pair in legacy)
            {
                writer.WriteStartElement("tag");
                writer.WriteAttributeString("name", pair.Key);
                writer.WriteAttributeString("scale", XmlConvert.ToString(pair.Value));
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
        }

        /// <summary>Reads both &lt;loopGroups&gt; (new) and &lt;tagScales&gt; (legacy) blocks.</summary>
        internal void ReadLoopGroupsXml(XmlNode node)
        {
            _loopGroups.Clear();
            _loopGroupSeq = 1;
            _tagLoopScales.Clear();
            int maxId = 0;
            foreach (XmlNode child in node.ChildNodes)
            {
                if (child.Name == "tagScales")
                {
                    foreach (XmlNode tagNode in child.ChildNodes)
                    {
                        if (tagNode.Name != "tag" || tagNode.Attributes == null)
                            continue;
                        string name = tagNode.Attributes["name"] != null ? tagNode.Attributes["name"].Value : "";
                        name = Interpolable.NormalizeTag(name);
                        if (name.Length == 0)
                            continue;
                        float scale = 1f;
                        if (tagNode.Attributes["scale"] != null)
                            scale = XmlConvert.ToSingle(tagNode.Attributes["scale"].Value);
                        if (scale <= 0f)
                            scale = 1f;
                        _tagLoopScales[name] = scale;
                    }
                }
                else if (child.Name == "loopGroups")
                {
                    foreach (XmlNode groupNode in child.ChildNodes)
                    {
                        if (groupNode.Name != "group" || groupNode.Attributes == null)
                            continue;
                        var g = new LoopGroupDefinition();
                        if (groupNode.Attributes["id"] != null)
                            g.id = XmlConvert.ToInt32(groupNode.Attributes["id"].Value);
                        else
                            g.id = _loopGroupSeq;
                        g.name = groupNode.Attributes["name"] != null ? groupNode.Attributes["name"].Value : ("loop" + g.id);
                        g.enabled = groupNode.Attributes["enabled"] == null || XmlConvert.ToBoolean(groupNode.Attributes["enabled"].Value);
                        if (groupNode.Attributes["scale"] != null)
                            g.scale = XmlConvert.ToSingle(groupNode.Attributes["scale"].Value);
                        if (groupNode.Attributes["color"] != null)
                            g.colorHex = groupNode.Attributes["color"].Value;
                        if (g.scale <= 0f)
                            g.scale = 1f;
                        if (g.id > maxId)
                            maxId = g.id;
                        _loopGroups.Add(g);
                    }
                }
            }
            _loopGroupSeq = maxId + 1;
            if (_loopGroups.Count > 0)
                LoopLogDebug("Loaded " + _loopGroups.Count + " loop group(s), nextId=" + _loopGroupSeq);
        }

        /// <summary>Legacy scenes store plain tag names on tracks and markers. Create matching groups and rewrite to aliases.</summary>
        internal void AutoMigrateLegacyGroups()
        {
            var legacyNames = new Dictionary<string, float>();

            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                    continue;
                foreach (string t in interp.tags)
                {
                    if (IsGroupAlias(t))
                        continue;
                    string n = Interpolable.NormalizeTag(t);
                    if (n.Length == 0)
                        continue;
                    float sc = 1f;
                    _tagLoopScales.TryGetValue(n, out sc);
                    legacyNames[n] = sc > 0f ? sc : 1f;
                }
            }
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack() == false)
                    continue;
                foreach (KeyValuePair<float, Keyframe> kv in interp.keyframes)
                {
                    foreach (string token in ParseMarkerValueTokens(kv.Value.value))
                    {
                        if (IsGroupAlias(token))
                            continue;
                        string n = Interpolable.NormalizeTag(token);
                        if (n.Length == 0)
                            continue;
                        float sc = 1f;
                        _tagLoopScales.TryGetValue(n, out sc);
                        legacyNames[n] = sc > 0f ? sc : 1f;
                    }
                }
            }
            foreach (KeyValuePair<string, float> pair in _tagLoopScales)
            {
                if (legacyNames.ContainsKey(pair.Key) == false && FindLoopGroupByName(pair.Key) == null)
                    legacyNames[pair.Key] = pair.Value > 0f ? pair.Value : 1f;
            }

            bool migrated = false;
            foreach (KeyValuePair<string, float> pair in legacyNames)
            {
                if (FindLoopGroupByName(pair.Key) != null)
                    continue;
                var g = new LoopGroupDefinition();
                g.id = _loopGroupSeq++;
                g.name = pair.Key;
                g.scale = pair.Value;
                _loopGroups.Add(g);
                migrated = true;
            }

            if (migrated == false)
                return;

            // Rewrite tags and marker values to the new aliases
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                {
                    List<float> times = interp.keyframes.Keys.ToList();
                    foreach (float t in times)
                    {
                        string s = interp.keyframes[t].value as string;
                        if (string.IsNullOrEmpty(s))
                            continue;
                        var tokens = ParseMarkerValueTokens(s);
                        if (tokens.All(IsGroupAlias))
                            continue;
                        if (tokens.Count == 1)
                        {
                            LoopGroupDefinition g = FindLoopGroupByTagKey(tokens[0]);
                            if (g != null)
                                interp.keyframes[t].value = GroupAlias(g);
                            continue;
                        }
                        var newTokens = new List<string>();
                        foreach (string token in tokens)
                        {
                            LoopGroupDefinition g = FindLoopGroupByTagKey(token);
                            newTokens.Add(g != null ? GroupAlias(g) : token);
                        }
                        interp.keyframes[t].value = string.Join(",", newTokens.ToArray());
                    }
                }
                else
                {
                    var newTags = new List<string>();
                    bool changed = false;
                    foreach (string t in interp.tags)
                    {
                        if (IsGroupAlias(t))
                        {
                            newTags.Add(t);
                            continue;
                        }
                        LoopGroupDefinition g = FindLoopGroupByName(t);
                        if (g != null)
                        {
                            newTags.Add(GroupAlias(g));
                            changed = true;
                        }
                        else if (t.Trim().Length > 0)
                            newTags.Add(t.Trim());
                    }
                    if (changed)
                        interp.SetTagsFromString(string.Join(",", newTags.ToArray()));
                }
            }
            LoopLog("Auto-migrated " + legacyNames.Count + " legacy tag(s) to loop groups.");
        }

        #endregion

        #region Toolbar Entry

        internal void ToggleLoopGroupEditor()
        {
            if (_loaded == false)
                return;
            if (_grpEdWindow == null)
                BuildLoopGroupEditorWindow();
            bool show = _grpEdWindow.activeSelf == false;
            if (show)
            {
                _grpEdWindow.SetActive(true);
                LoopGroupEditorRefresh();
            }
            else
            {
                SaveLoopGroupWindowPos();
                _grpEdWindow.SetActive(false);
            }
        }

        private void SaveLoopGroupWindowPos()
        {
            if (_grpEdWindowRt == null)
                return;
            if (ConfigLoopGroupWindowX != null)
                ConfigLoopGroupWindowX.Value = _grpEdWindowRt.anchoredPosition.x;
            if (ConfigLoopGroupWindowY != null)
                ConfigLoopGroupWindowY.Value = _grpEdWindowRt.anchoredPosition.y;
        }

        #endregion

    }
}
