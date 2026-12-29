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
                case "from": return "From";
                case "to": return "To";
                case "stat": return "Stat";
                case "end": return "End";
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

        #region Loop Group Editor Window

        private static readonly string[] GrpEdPalette =
        {
            "#e05a5a", "#e08a3c", "#d8c04a", "#7ec25a", "#4ab08a", "#4aa8c2",
            "#5a7ec8", "#8a6ac8", "#c86ab8", "#c25a7a", "#9aa5b5", "#b58a5a"
        };

        private sealed class GrpEdGroupRow
        {
            public GameObject go;
            public Image bg;
            public Button btn;
            public Image color;
            public Text name;
            public Text err;
            public int gid;
        }

        private sealed class GrpEdMarkerRow
        {
            public GameObject go;
            public Image bg;
            public Image color;
            public Text kind;
            public Text time;
            public Button jump;
            public Button select;
            public Button del;
        }

        private sealed class GrpEdMemberRow
        {
            public GameObject go;
            public Image bg;
            public Toggle bind;
            public Text name;
            public Button selectBtn;
            public Button removeBtn;
            public int trackHash;
        }

        private GameObject _grpEdWindow;
        private RectTransform _grpEdWindowRt;
        internal int _grpEdSelectedId;
        private bool _grpEdAddMode;
        private string _grpEdSearch = "";
        private bool _grpEdSuppressEnableEvent;

        private RectTransform _grpEdGroupContent;
        private Text _grpEdGroupEmpty;
        private readonly List<GrpEdGroupRow> _grpEdGroupRows = new List<GrpEdGroupRow>();

        private RectTransform _grpEdMarkerContent;
        private readonly List<GrpEdMarkerRow> _grpEdMarkerRows = new List<GrpEdMarkerRow>();
        private Text _grpEdMarkerEmpty;

        private RectTransform _grpEdMemberContent;
        private readonly List<GrpEdMemberRow> _grpEdMemberRows = new List<GrpEdMemberRow>();
        private Text _grpEdMemberEmpty;

        private Button _grpEdNameBtn;
        private Text _grpEdNameText;
        private Image _grpEdSwatch;
        private Toggle _grpEdEnableToggle;
        private Button _grpEdColorBtn;
        private Button _grpEdMembersBtn;
        private Button _grpEdJumpBtn;
        private Button _grpEdBakeBtn;
        private Button _grpEdDeleteBtn;
        private Text _grpEdInfoText;
        private Button _grpEdMkFrom;
        private Button _grpEdMkTo;
        private Button _grpEdMkStat;
        private Button _grpEdMkEnd;
        private Text _grpEdMembersHeader;
        private Button _grpEdMemberAddBtn;
        private Button _grpEdMemberBackBtn;
        private InputField _grpEdSearchField;
        private InputField _grpEdRenameField;
        private GameObject _grpEdDetailRoot;

        private static readonly Color GrpEdCanvasColor = new Color(0.094f, 0.094f, 0.113f, 0.98f);
        private static readonly Color GrpEdPanelColor = new Color(0.141f, 0.141f, 0.165f, 1f);
        private static readonly Color GrpEdRowSelColor = new Color(0.21f, 0.23f, 0.29f, 1f);
        private static readonly Color GrpEdRowHoverColor = new Color(0.17f, 0.18f, 0.23f, 1f);
        private static readonly Color GrpEdTextColor = new Color(0.91f, 0.92f, 0.94f, 1f);
        private static readonly Color GrpEdSubTextColor = new Color(0.58f, 0.63f, 0.69f, 1f);
        private static readonly Color GrpErrColor = new Color(0.93f, 0.36f, 0.36f, 1f);

        // High-contrast checkbox palette (user's dark UI spec: control #323c4a, selection teal, text #e8ecf2)
        private static readonly Color GrpEdToggleBgColor = new Color(0.196f, 0.235f, 0.290f, 1f);    // #323c4a
        private static readonly Color GrpEdToggleBorderColor = new Color(0.310f, 0.373f, 0.443f, 1f); // #4f5f71
        private static readonly Color GrpEdToggleOnBgColor = new Color(0.184f, 0.353f, 0.329f, 1f);
        private static readonly Color GrpEdToggleCheckColor = new Color(0.447f, 0.847f, 0.776f, 1f); // #72d8c6
        private static readonly Color GrpEdBrightTextColor = new Color(0.910f, 0.922f, 0.941f, 1f);  // #e8ecf2

        private static Color GrpEdBrighten(Color c)
        {
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            if (v < 0.85f)
                v = 0.85f;
            if (s > 0.55f)
                s = 0.55f;
            return Color.HSVToRGB(h, s, v);
        }

        /// <summary>High-contrast checkbox styling: bordered #323c4a box, bright teal check, clear label.</summary>
        private static void GrpEdStyleToggle(Toggle t)
        {
            Image bg = t.targetGraphic as Image;
            if (bg != null)
            {
                bg.color = GrpEdToggleBgColor;
                Outline o = bg.gameObject.GetComponent<Outline>();
                if (o == null)
                    o = bg.gameObject.AddComponent<Outline>();
                o.effectColor = GrpEdToggleBorderColor;
                o.effectDistance = new Vector2(1f, -1f);
                bg.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 22f);
                bg.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 22f);
            }
            Image checkImage = t.graphic as Image;
            if (checkImage != null)
            {
                checkImage.color = GrpEdToggleCheckColor;
                checkImage.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 16f);
                checkImage.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 16f);
            }
            Text label = t.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                if (label.gameObject.name.Contains("XUAIGNORE") == false)
                    label.gameObject.name += "(XUAIGNORE)";
                label.fontSize = 13;
                label.resizeTextForBestFit = false;
                label.color = GrpEdBrightTextColor;
                label.rectTransform.offsetMin = new Vector2(26f, 1f);
                label.rectTransform.offsetMax = new Vector2(-4f, -2f);
            }
            GrpEdUpdateToggleVisual(t);
        }

        private static void GrpEdUpdateToggleVisual(Toggle t)
        {
            if (t == null)
                return;
            Image bg = t.targetGraphic as Image;
            if (bg != null)
                bg.color = t.isOn ? GrpEdToggleOnBgColor : GrpEdToggleBgColor;
        }

        private void StartGrpEdRename()
        {
            LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
            if (g == null)
                return;
            _grpEdRenameField.gameObject.SetActive(true);
            _grpEdRenameField.text = g.name;
            _grpEdRenameField.ActivateInputField();
            _grpEdRenameField.Select();
        }

        private void CycleGrpEdColor(LoopGroupDefinition g)
        {
            if (g == null)
                return;
            string cur = (g.colorHex ?? "").ToLowerInvariant();
            int idx = Array.IndexOf(GrpEdPalette, cur);
            int next = (idx + 1) % (GrpEdPalette.Length + 1);
            g.colorHex = next == GrpEdPalette.Length ? "" : GrpEdPalette[next];
            LoopGroupEditorRefresh();
        }

        internal void GrpEdPlaceMarker(string kind)
        {
            LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
            if (g == null)
                return;
            float t = _playbackTime % _duration;
            if (PlaceLoopMarker(kind, g, t))
                ShowToast(MarkerKindLabel(kind) + " 标记已放在 " + t.ToString("0.###") + "s (" + g.name + ")");
        }

        private static void GrpEdPlace(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void GrpEdStyleText(Text t, int size, Color c)
        {
            if (t.gameObject.name.Contains("XUAIGNORE") == false)
                t.gameObject.name += "(XUAIGNORE)";
            t.fontSize = size;
            t.resizeTextForBestFit = false;
            t.color = c;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
        }

        /// <summary>Mark every Text under root so XUnity.AutoTranslator leaves our Chinese UI alone.</summary>
        private static void GrpEdMarkNoTranslate(Transform root)
        {
            foreach (Text t in root.GetComponentsInChildren<Text>(true))
            {
                if (t.gameObject.name.Contains("XUAIGNORE") == false)
                    t.gameObject.name += "(XUAIGNORE)";
            }
        }

        private static RectTransform GrpEdMakeRow(Transform parent, float height)
        {
            GameObject go = new GameObject("Row", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            LayoutElement le = go.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            le.flexibleWidth = 1f;
            return rt;
        }

        private static ScrollRect GrpEdMakeScroll(Transform parent, string name, RectTransform fullRect)
        {
            ScrollRect scroll = UIUtility.CreateScrollView(name, parent);
            RectTransform srt = scroll.GetComponent<RectTransform>();
            srt.anchorMin = fullRect.anchorMin;
            srt.anchorMax = fullRect.anchorMax;
            srt.pivot = fullRect.pivot;
            srt.anchoredPosition = fullRect.anchoredPosition;
            srt.sizeDelta = fullRect.sizeDelta;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 20f;

            RectTransform content = scroll.content;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.spacing = 3f;
            vlg.padding = new RectOffset(2, 2, 2, 2);

            ContentSizeFitter csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return scroll;
        }

        private void BuildLoopGroupEditorWindow()
        {
            GameObject windowGo = new GameObject("Loop Group Window", typeof(RectTransform), typeof(Image));
            _grpEdWindow = windowGo;
            RectTransform rt = (RectTransform)windowGo.transform;
            rt.SetParent(_ui.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(880f, 570f);
            Image bg = windowGo.GetComponent<Image>();
            bg.color = GrpEdCanvasColor;
            bg.raycastTarget = true;
            _grpEdWindowRt = rt;

            float x, y;
            if (ConfigLoopGroupWindowX != null && ConfigLoopGroupWindowX.Value > -900f && ConfigLoopGroupWindowY != null && ConfigLoopGroupWindowY.Value > -900f)
            {
                x = ConfigLoopGroupWindowX.Value;
                y = ConfigLoopGroupWindowY.Value;
            }
            else
            {
                x = 0f;
                y = 40f;
            }
            rt.anchoredPosition = new Vector2(x, y);
            windowGo.AddComponent<LoopGroupEditorUpdater>();

            // --- Top bar ---
            GameObject topGo = new GameObject("Top", typeof(RectTransform), typeof(Image));
            topGo.transform.SetParent(rt, false);
            RectTransform topRt = (RectTransform)topGo.transform;
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = Vector2.zero;
            topRt.sizeDelta = new Vector2(0f, 32f);
            topGo.GetComponent<Image>().color = GrpEdPanelColor;

            Text title = UIUtility.CreateText("Title", topGo.transform, "循环组 Loop Groups");
            GrpEdPlace(title.rectTransform, 10f, 4f, 300f, 24f);
            GrpEdStyleText(title, 15, GrpEdTextColor);
            title.fontStyle = FontStyle.Bold;

            Button closeBtn = UIUtility.CreateButton("Close", topGo.transform, "✕");
            GrpEdPlace((RectTransform)closeBtn.transform, 880f - 38f, 4f, 30f, 24f);
            closeBtn.onClick.AddListener(() => ToggleLoopGroupEditor());

            UIUtility.MakeObjectDraggable(topRt, rt, (RectTransform)_ui.transform);

            // --- Body ---
            GameObject bodyGo = new GameObject("Body", typeof(RectTransform));
            bodyGo.transform.SetParent(rt, false);
            RectTransform bodyRt = (RectTransform)bodyGo.transform;
            bodyRt.anchorMin = new Vector2(0f, 0f);
            bodyRt.anchorMax = new Vector2(1f, 1f);
            bodyRt.pivot = new Vector2(0.5f, 0.5f);
            bodyRt.offsetMin = new Vector2(6f, 6f);
            bodyRt.offsetMax = new Vector2(-6f, -36f);
            float bodyW = 880f - 12f;
            float bodyH = 570f - 42f;

            // --- Left panel: group list ---
            GameObject leftGo = new GameObject("Left", typeof(RectTransform), typeof(Image));
            leftGo.transform.SetParent(bodyGo.transform, false);
            RectTransform leftRt = (RectTransform)leftGo.transform;
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(0f, 1f);
            leftRt.pivot = new Vector2(0f, 0.5f);
            leftRt.anchoredPosition = new Vector2(0f, 0f);
            leftRt.sizeDelta = new Vector2(232f, 0f);
            leftGo.GetComponent<Image>().color = GrpEdPanelColor;

            Text leftTitle = UIUtility.CreateText("LeftTitle", leftGo.transform, "循环组");
            GrpEdPlace(leftTitle.rectTransform, 8f, 6f, 120f, 20f);
            GrpEdStyleText(leftTitle, 13, GrpEdTextColor);

            Button newBtn = UIUtility.CreateButton("NewGroup", leftGo.transform, "＋ 新建");
            GrpEdPlace((RectTransform)newBtn.transform, 232f - 8f - 74f, 4f, 74f, 24f);
            newBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = CreateLoopGroup("", 1f);
                _grpEdSelectedId = g.id;
                LoopGroupEditorRefresh();
            });

            var groupScrollRect = GrpEdMakeScroll(leftGo.transform, "GroupScroll", MakeRect(4f, 32f, 224f, bodyH - 36f));
            _grpEdGroupContent = groupScrollRect.content;

            _grpEdGroupEmpty = UIUtility.CreateText("Empty", _grpEdGroupContent, "还没有循环组\n点右上「＋新建」创建");
            GrpEdStyleText(_grpEdGroupEmpty, 12, GrpEdSubTextColor);
            _grpEdGroupEmpty.alignment = TextAnchor.MiddleCenter;
            LayoutElement emptyLe = _grpEdGroupEmpty.gameObject.AddComponent<LayoutElement>();
            emptyLe.minHeight = 60f;
            emptyLe.preferredHeight = 60f;

            // --- Right panel: detail ---
            GameObject rightGo = new GameObject("Right", typeof(RectTransform));
            rightGo.transform.SetParent(bodyGo.transform, false);
            RectTransform rightRt = (RectTransform)rightGo.transform;
            float rightX = 236f;
            float rightW = bodyW - rightX;
            _grpEdDetailRoot = rightGo;
            rightRt.anchorMin = new Vector2(0f, 0f);
            rightRt.anchorMax = new Vector2(1f, 1f);
            rightRt.offsetMin = new Vector2(rightX, 0f);
            rightRt.offsetMax = new Vector2(0f, 0f);

            // Header row
            _grpEdSwatch = UIUtility.CreateImage("Swatch", rightGo.transform);
            GrpEdPlace(_grpEdSwatch.rectTransform, 6f, 6f, 22f, 22f);

            _grpEdNameBtn = UIUtility.CreateButton("Name", rightGo.transform, "(未选择)");
            GrpEdPlace((RectTransform)_grpEdNameBtn.transform, 34f, 3f, 170f, 28f);
            _grpEdNameText = _grpEdNameBtn.GetComponentInChildren<Text>();
            GrpEdStyleText(_grpEdNameText, 14, GrpEdTextColor);

            float bx = rightW - 6f;
            Button PlaceH(string n, string label, float w)
            {
                Button b = UIUtility.CreateButton(n, rightGo.transform, label);
                bx -= w;
                GrpEdPlace((RectTransform)b.transform, bx, 3f, w, 26f);
                return b;
            }
            _grpEdDeleteBtn = PlaceH("Delete", "删除", 52f);
            _grpEdBakeBtn = PlaceH("Bake", "烘焙", 52f);
            _grpEdJumpBtn = PlaceH("Jump", "跳转", 52f);
            _grpEdMembersBtn = PlaceH("Members", "成员", 52f);
            _grpEdColorBtn = PlaceH("Color", "配色", 52f);
            _grpEdEnableToggle = UIUtility.CreateToggle("Enable", rightGo.transform, "启用");
            GrpEdPlace((RectTransform)_grpEdEnableToggle.transform, bx - 100f, 3f, 96f, 26f);
            GrpEdStyleToggle(_grpEdEnableToggle);

            // Info text
            _grpEdInfoText = UIUtility.CreateText("Info", rightGo.transform, "");
            GrpEdPlace(_grpEdInfoText.rectTransform, 8f, 36f, rightW - 16f, 52f);
            GrpEdStyleText(_grpEdInfoText, 12, GrpEdSubTextColor);

            // Marker placement row
            Button Mk(string n, string label, float x2)
            {
                Button b = UIUtility.CreateButton(n, rightGo.transform, label);
                GrpEdPlace((RectTransform)b.transform, x2, 92f, 54f, 24f);
                return b;
            }
            _grpEdMkFrom = Mk("MkFrom", "From", 8f);
            _grpEdMkTo = Mk("MkTo", "To", 66f);
            _grpEdMkStat = Mk("MkStat", "Stat", 124f);
            _grpEdMkEnd = Mk("MkEnd", "End", 182f);
            Text mkHint = UIUtility.CreateText("MkHint", rightGo.transform, "标记 (按钮=在光标处放置/移动; 每组 From/To 唯一)");
            GrpEdPlace(mkHint.rectTransform, 242f, 92f, rightW - 248f, 24f);
            GrpEdStyleText(mkHint, 11, GrpEdSubTextColor);

            // Markers list
            float markersH = bodyH - 122f - 236f;
            var markerScroll = GrpEdMakeScroll(rightGo.transform, "MarkerScroll", MakeRect(8f, 122f, rightW - 16f, markersH));
            _grpEdMarkerContent = markerScroll.content;
            _grpEdMarkerEmpty = UIUtility.CreateText("Empty", _grpEdMarkerContent, "该组暂无标记");
            GrpEdStyleText(_grpEdMarkerEmpty, 12, GrpEdSubTextColor);
            _grpEdMarkerEmpty.alignment = TextAnchor.MiddleCenter;
            LayoutElement mEmptyLe = _grpEdMarkerEmpty.gameObject.AddComponent<LayoutElement>();
            mEmptyLe.minHeight = 60f;
            mEmptyLe.preferredHeight = 60f;

            // Members section (bottom, height 228)
            GameObject membersGo = new GameObject("Members", typeof(RectTransform), typeof(Image));
            membersGo.transform.SetParent(rightGo.transform, false);
            RectTransform membersRt = (RectTransform)membersGo.transform;
            membersRt.anchorMin = new Vector2(0f, 0f);
            membersRt.anchorMax = new Vector2(1f, 0f);
            membersRt.pivot = new Vector2(0.5f, 0f);
            membersRt.anchoredPosition = Vector2.zero;
            membersRt.sizeDelta = new Vector2(0f, 228f);
            membersGo.GetComponent<Image>().color = GrpEdPanelColor;

            _grpEdMembersHeader = UIUtility.CreateText("Header", membersGo.transform, "成员业务轨");
            GrpEdPlace(_grpEdMembersHeader.rectTransform, 8f, 4f, 300f, 20f);
            GrpEdStyleText(_grpEdMembersHeader, 13, GrpEdTextColor);

            _grpEdMemberBackBtn = UIUtility.CreateButton("Back", membersGo.transform, "✕ 完成");
            GrpEdPlace((RectTransform)_grpEdMemberBackBtn.transform, rightW - 6f - 70f, 2f, 70f, 24f);
            _grpEdMemberBackBtn.onClick.AddListener(() => { _grpEdAddMode = false; LoopGroupEditorRefresh(); });

            _grpEdMemberAddBtn = UIUtility.CreateButton("Add", membersGo.transform, "＋ 添加成员");
            GrpEdPlace((RectTransform)_grpEdMemberAddBtn.transform, rightW - 6f - 70f - 6f - 92f, 2f, 92f, 24f);
            _grpEdMemberAddBtn.onClick.AddListener(() => { _grpEdAddMode = true; LoopGroupEditorRefresh(); });

            _grpEdSearchField = UIUtility.CreateInputField("Search", membersGo.transform, "搜索轨道名...");
            GrpEdPlace((RectTransform)_grpEdSearchField.transform, rightW - 6f - 70f - 6f - 92f - 6f - 160f, 2f, 160f, 24f);
            _grpEdSearchField.onValueChanged.AddListener(s => { _grpEdSearch = s; LoopGroupEditorRefresh(); });

            var memberScroll = GrpEdMakeScroll(membersGo.transform, "MemberScroll", MakeRect(4f, 30f, rightW - 8f, 228f - 34f));
            _grpEdMemberContent = memberScroll.content;
            _grpEdMemberEmpty = UIUtility.CreateText("Empty", _grpEdMemberContent, "无成员");
            GrpEdStyleText(_grpEdMemberEmpty, 12, GrpEdSubTextColor);
            _grpEdMemberEmpty.alignment = TextAnchor.MiddleCenter;
            LayoutElement memEmptyLe = _grpEdMemberEmpty.gameObject.AddComponent<LayoutElement>();
            memEmptyLe.minHeight = 40f;
            memEmptyLe.preferredHeight = 40f;

            // Shared rename field (hidden until used)
            _grpEdRenameField = UIUtility.CreateInputField("Rename", rightGo.transform, "组名");
            GrpEdPlace((RectTransform)_grpEdRenameField.transform, 34f, 3f, 170f, 28f);
            _grpEdRenameField.gameObject.SetActive(false);
            _grpEdRenameField.onEndEdit.AddListener(s =>
            {
                _grpEdRenameField.gameObject.SetActive(false);
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                RenameLoopGroup(g, s);
                LoopGroupEditorRefresh();
            });

            // Wire the header actions (group is resolved at click time from the current selection)
            _grpEdNameBtn.onClick.AddListener(StartGrpEdRename);
            _grpEdEnableToggle.onValueChanged.AddListener(v =>
            {
                if (_grpEdSuppressEnableEvent)
                    return;
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                g.enabled = v;
                GrpEdUpdateToggleVisual(_grpEdEnableToggle);
                LoopGroupEditorRefresh();
            });
            _grpEdColorBtn.onClick.AddListener(() => CycleGrpEdColor(GetLoopGroup(_grpEdSelectedId)));
            _grpEdMembersBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                SelectInterpolable(GetGroupMembers(g.id).ToArray());
                ShowToast("已选中组成员轨: " + g.name);
            });
            _grpEdJumpBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                List<LoopMarkerRef> markers = CollectGroupMarkers(g.id);
                LoopMarkerRef from = markers.FirstOrDefault(m => m.kind == "from");
                if (from == null)
                    from = markers.FirstOrDefault(m => m.kind == "stat");
                if (from != null)
                {
                    SeekPlaybackTime(from.time);
                    ShowToast("跳转到 " + g.name + " @" + from.time.ToString("0.###") + "s");
                }
                else
                    ShowToast("该组还没有可跳转的标记");
            });
            _grpEdBakeBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                BakeLoopTag(GroupAlias(g));
            });
            _grpEdDeleteBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                UIUtility.DisplayConfirmationDialog(result =>
                {
                    if (result == false)
                        return;
                    DeleteLoopGroup(g);
                    LoopGroupEditorRefresh();
                }, "删除循环组 \"" + g.name + "\"? (成员标记同步移除)");
            });
            _grpEdMkFrom.onClick.AddListener(() => GrpEdPlaceMarker("from"));
            _grpEdMkTo.onClick.AddListener(() => GrpEdPlaceMarker("to"));
            _grpEdMkStat.onClick.AddListener(() => GrpEdPlaceMarker("stat"));
            _grpEdMkEnd.onClick.AddListener(() => GrpEdPlaceMarker("end"));

            GrpEdMarkNoTranslate(rt);
        }

        private static RectTransform MakeRect(float x, float y, float w, float h)
        {
            GameObject go = new GameObject("RectDef", typeof(RectTransform));
            RectTransform r = (RectTransform)go.transform;
            GrpEdPlace(r, x, y, w, h);
            return r;
        }

        private void SelectGrpEdGroup(int gid)
        {
            if (_grpEdSelectedId == gid)
                return;
            _grpEdSelectedId = gid;
            _grpEdAddMode = false;
            LoopGroupEditorRefresh();
        }

        internal void LoopGroupEditorRefresh()
        {
            if (_grpEdWindow == null || _grpEdWindow.activeSelf == false)
                return;
            LoopGroupEditorRefreshGroupList();
            LoopGroupEditorRefreshDetail();
            GrpEdMarkNoTranslate(_grpEdWindowRt);
        }

        private GrpEdGroupRow CreateGrpEdGroupRow()
        {
            var r = new GrpEdGroupRow();
            RectTransform rowRt = GrpEdMakeRow(_grpEdGroupContent, 26f);
            r.go = rowRt.gameObject;
            r.bg = rowRt.gameObject.AddComponent<Image>();
            r.bg.color = Color.clear;
            r.bg.raycastTarget = true;
            r.btn = rowRt.gameObject.AddComponent<Button>();
            r.btn.targetGraphic = r.bg;
            r.btn.transition = Selectable.Transition.None;
            GrpEdGroupRow rowCopy = r;
            r.btn.onClick.AddListener(() => SelectGrpEdGroup(rowCopy.gid));

            GameObject cgo = new GameObject("Color", typeof(RectTransform), typeof(Image));
            cgo.transform.SetParent(rowRt, false);
            r.color = cgo.GetComponent<Image>();
            GrpEdPlace(r.color.rectTransform, 6f, 6f, 14f, 14f);

            r.name = UIUtility.CreateText("Name", rowRt, "");
            GrpEdPlace(r.name.rectTransform, 26f, 4f, 150f, 20f);
            GrpEdStyleText(r.name, 13, GrpEdTextColor);

            r.err = UIUtility.CreateText("Err", rowRt, "");
            GrpEdPlace(r.err.rectTransform, 190f, 4f, 34f, 20f);
            GrpEdStyleText(r.err, 13, GrpErrColor);
            return r;
        }

        private void LoopGroupEditorRefreshGroupList()
        {
            if (_grpEdSelectedId != 0 && GetLoopGroup(_grpEdSelectedId) == null)
                _grpEdSelectedId = _loopGroups.Count > 0 ? _loopGroups[0].id : 0;

            bool hasGroups = _loopGroups.Count > 0;
            _grpEdGroupEmpty.gameObject.SetActive(hasGroups == false);

            int i = 0;
            foreach (LoopGroupDefinition g in _loopGroups.OrderBy(x => x.id))
            {
                GrpEdGroupRow r;
                if (i < _grpEdGroupRows.Count)
                    r = _grpEdGroupRows[i];
                else
                {
                    r = CreateGrpEdGroupRow();
                    _grpEdGroupRows.Add(r);
                }
                r.go.SetActive(true);
                r.gid = g.id;
                r.color.color = GetLoopGroupColor(g);
                r.name.text = g.name + (g.enabled ? "" : " (停用)");
                List<string> errs;
                List<string> warns;
                DiagnoseQuick(g, out errs, out warns);
                r.err.text = errs.Count > 0 ? "!" : "";
                r.bg.color = g.id == _grpEdSelectedId ? GrpEdRowSelColor : Color.clear;
                i++;
            }
            for (; i < _grpEdGroupRows.Count; i++)
                _grpEdGroupRows[i].go.SetActive(false);
        }

        private void DiagnoseQuick(LoopGroupDefinition g, out List<string> errors, out List<string> warnings)
        {
            errors = new List<string>();
            warnings = new List<string>();
            try
            {
                DiagnoseLoopGroup(g, errors, warnings);
            }
            catch (Exception e)
            {
                errors.Add("诊断异常: " + e.Message);
            }
        }

        private GrpEdMarkerRow CreateGrpEdMarkerRow()
        {
            var r = new GrpEdMarkerRow();
            RectTransform rowRt = GrpEdMakeRow(_grpEdMarkerContent, 26f);
            r.go = rowRt.gameObject;
            r.bg = rowRt.gameObject.AddComponent<Image>();
            r.bg.color = Color.clear;

            GameObject cgo = new GameObject("Color", typeof(RectTransform), typeof(Image));
            cgo.transform.SetParent(rowRt, false);
            r.color = cgo.GetComponent<Image>();
            GrpEdPlace(r.color.rectTransform, 4f, 6f, 14f, 14f);

            r.kind = UIUtility.CreateText("Kind", rowRt, "");
            GrpEdPlace(r.kind.rectTransform, 24f, 4f, 48f, 20f);
            GrpEdStyleText(r.kind, 13, GrpEdTextColor);

            r.time = UIUtility.CreateText("Time", rowRt, "");
            GrpEdPlace(r.time.rectTransform, 76f, 4f, 80f, 20f);
            GrpEdStyleText(r.time, 13, GrpEdSubTextColor);

            r.jump = UIUtility.CreateButton("Jump", rowRt, "跳转");
            GrpEdPlace((RectTransform)r.jump.transform, 170f, 2f, 48f, 22f);
            r.select = UIUtility.CreateButton("Select", rowRt, "选中");
            GrpEdPlace((RectTransform)r.select.transform, 222f, 2f, 48f, 22f);
            r.del = UIUtility.CreateButton("Del", rowRt, "删除");
            GrpEdPlace((RectTransform)r.del.transform, 274f, 2f, 48f, 22f);
            return r;
        }

        private static readonly Dictionary<string, Color> MarkerKindColor = new Dictionary<string, Color>
        {
            { "from", new Color(0.36f, 0.76f, 0.42f, 1f) },
            { "to", new Color(0.85f, 0.65f, 0.30f, 1f) },
            { "stat", new Color(0.36f, 0.62f, 0.86f, 1f) },
            { "end", new Color(0.80f, 0.38f, 0.38f, 1f) }
        };

        private GrpEdMemberRow CreateGrpEdMemberRow()
        {
            var r = new GrpEdMemberRow();
            RectTransform rowRt = GrpEdMakeRow(_grpEdMemberContent, 26f);
            r.go = rowRt.gameObject;
            r.bg = rowRt.gameObject.AddComponent<Image>();
            r.bg.color = Color.clear;

            r.bind = UIUtility.CreateToggle("Bind", rowRt, "");
            GrpEdPlace((RectTransform)r.bind.transform, 2f, 2f, 24f, 22f);
            GrpEdStyleToggle(r.bind);

            r.name = UIUtility.CreateText("Name", rowRt, "");
            GrpEdPlace(r.name.rectTransform, 30f, 4f, 560f, 20f);
            GrpEdStyleText(r.name, 12, GrpEdTextColor);

            r.selectBtn = UIUtility.CreateButton("Select", rowRt, "选中轨");
            GrpEdPlace((RectTransform)r.selectBtn.transform, 600f, 2f, 56f, 22f);
            r.removeBtn = UIUtility.CreateButton("Remove", rowRt, "移除");
            GrpEdPlace((RectTransform)r.removeBtn.transform, 660f, 2f, 56f, 22f);
            return r;
        }

        private void LoopGroupEditorRefreshDetail()
        {
            bool has = _grpEdSelectedId != 0;
            LoopGroupDefinition g = has ? GetLoopGroup(_grpEdSelectedId) : null;
            has = g != null;
            _grpEdDetailRoot.SetActive(true);
            _grpEdNameBtn.interactable = has;
            _grpEdEnableToggle.interactable = has;
            _grpEdColorBtn.interactable = has;
            _grpEdMembersBtn.interactable = has;
            _grpEdJumpBtn.interactable = has;
            _grpEdBakeBtn.interactable = has;
            _grpEdDeleteBtn.interactable = has;
            _grpEdMkFrom.interactable = has;
            _grpEdMkTo.interactable = has;
            _grpEdMkStat.interactable = has;
            _grpEdMkEnd.interactable = has;

            List<LoopMarkerRef> markers = has ? CollectGroupMarkers(g.id) : new List<LoopMarkerRef>();
            List<string> errs;
            List<string> warns;
            DiagnoseQuick(g ?? new LoopGroupDefinition(), out errs, out warns);

            if (has == false)
            {
                _grpEdNameText.text = "(未选择)";
                _grpEdInfoText.text = "左侧选择或新建一个循环组";
                _grpEdSwatch.color = new Color(0.3f, 0.3f, 0.3f, 1f);
            }
            else
            {
                _grpEdNameText.text = g.name + (g.enabled ? "" : "  (已停用)");
                _grpEdSwatch.color = GetLoopGroupColor(g);
                _grpEdSuppressEnableEvent = true;
                _grpEdEnableToggle.isOn = g.enabled;
                _grpEdSuppressEnableEvent = false;
                GrpEdUpdateToggleVisual(_grpEdEnableToggle);

                var lines = new List<string>();
                if (errs.Count > 0)
                {
                    foreach (string e in errs)
                        lines.Add("✕ " + e);
                    _grpEdInfoText.color = GrpErrColor;
                }
                else
                {
                    float f = markers.First(m => m.kind == "from").time;
                    float t = markers.First(m => m.kind == "to").time;
                    lines.Add("✓ 区间 " + f.ToString("0.###") + " ~ " + t.ToString("0.###") + "s  |  成员 " + CountGroupMembersAll(g.id) + " 轨  |  Stat " + markers.Count(m => m.kind == "stat") + " / End " + markers.Count(m => m.kind == "end"));
                    _grpEdInfoText.color = GrpEdSubTextColor;
                }
                foreach (string w in warns)
                    lines.Add("· " + w);
                _grpEdInfoText.text = string.Join("\n", lines.ToArray());
            }

            // markers
            _grpEdMarkerEmpty.gameObject.SetActive(has == false || markers.Count == 0);
            int i = 0;
            if (has)
            {
                foreach (LoopMarkerRef m in markers)
                {
                    GrpEdMarkerRow r;
                    if (i < _grpEdMarkerRows.Count)
                        r = _grpEdMarkerRows[i];
                    else
                    {
                        r = CreateGrpEdMarkerRow();
                        _grpEdMarkerRows.Add(r);
                    }
                    r.go.SetActive(true);
                    Color kc;
                    r.color.color = MarkerKindColor.TryGetValue(m.kind, out kc) ? kc : Color.white;
                    r.kind.text = MarkerKindLabel(m.kind);
                    r.time.text = m.time.ToString("0.###") + "s";
                    r.jump.onClick.RemoveAllListeners();
                    r.jump.onClick.AddListener(() => SeekPlaybackTime(m.time));
                    r.select.onClick.RemoveAllListeners();
                    r.select.onClick.AddListener(() => SelectKeyframes(new KeyValuePair<float, Keyframe>(m.time, m.kf)));
                    r.del.onClick.RemoveAllListeners();
                    r.del.onClick.AddListener(() => { DeleteLoopMarker(m); LoopGroupEditorRefresh(); });
                    i++;
                }
            }
            for (; i < _grpEdMarkerRows.Count; i++)
                _grpEdMarkerRows[i].go.SetActive(false);

            // members / candidates
            RefreshGrpEdMemberSection(has ? g : null);
        }

        private void RefreshGrpEdMemberSection(LoopGroupDefinition g)
        {
            bool addMode = _grpEdAddMode && g != null;
            _grpEdMemberBackBtn.gameObject.SetActive(addMode);
            _grpEdSearchField.gameObject.SetActive(addMode);
            _grpEdMemberAddBtn.gameObject.SetActive(!addMode);

            List<Interpolable> list;
            if (addMode)
            {
                string q = (_grpEdSearch ?? "").Trim().ToLowerInvariant();
                list = _interpolables.Values
                    .Where(interp => interp.IsLoopConfigTrack() == false)
                    .Where(interp => q.Length == 0
                        || (string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias).ToLowerInvariant().Contains(q))
                    .OrderBy(interp => string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias)
                    .Take(400)
                    .ToList();
                _grpEdMembersHeader.text = "添加成员 (勾选加入, 显示 " + list.Count + " 条, 可搜索)";
            }
            else
            {
                list = _interpolables.Values
                    .Where(interp => interp.IsLoopConfigTrack() == false && interp.HasTag(GroupAlias(g)))
                    .ToList();
                _grpEdMembersHeader.text = "成员业务轨 (" + list.Count + ")";
            }
            _grpEdMemberEmpty.gameObject.SetActive(list.Count == 0);
            _grpEdMemberEmpty.text = addMode ? "没有匹配的业务轨" : "无成员 — 点右上「＋ 添加成员」";

            int i = 0;
            foreach (Interpolable interp in list)
            {
                GrpEdMemberRow r;
                if (i < _grpEdMemberRows.Count)
                    r = _grpEdMemberRows[i];
                else
                {
                    r = CreateGrpEdMemberRow();
                    _grpEdMemberRows.Add(r);
                }
                r.go.SetActive(true);
                r.trackHash = interp.GetHashCode();
                bool member = interp.HasTag(GroupAlias(g));
                r.name.text = (string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias) + (interp.enabled ? "" : " (轨停用)");

                r.bind.onValueChanged.RemoveAllListeners();
                r.bind.isOn = member;
                GrpEdUpdateToggleVisual(r.bind);
                Interpolable interpCopy = interp;
                GrpEdMemberRow rowCopy = r;
                LoopGroupDefinition gCopy = g;
                if (addMode)
                {
                    // add mode: checkbox directly toggles membership
                    r.bind.onValueChanged.AddListener(v =>
                    {
                        SetTrackGroup(interpCopy, gCopy, v);
                        GrpEdUpdateToggleVisual(rowCopy.bind);
                        LoopGroupEditorRefreshGroupList();
                        LoopGroupEditorRefreshDetail();
                    });
                }
                else
                {
                    // normal mode: checkbox also toggles (quick unbind)
                    r.bind.onValueChanged.AddListener(v =>
                    {
                        SetTrackGroup(interpCopy, gCopy, v);
                        GrpEdUpdateToggleVisual(rowCopy.bind);
                        LoopGroupEditorRefreshGroupList();
                        LoopGroupEditorRefreshDetail();
                    });
                }

                r.selectBtn.gameObject.SetActive(!addMode);
                r.selectBtn.onClick.RemoveAllListeners();
                r.selectBtn.onClick.AddListener(() => SelectInterpolable(interpCopy));

                r.removeBtn.gameObject.SetActive(!addMode);
                r.removeBtn.onClick.RemoveAllListeners();
                r.removeBtn.onClick.AddListener(() => { SetTrackGroup(interpCopy, gCopy, false); LoopGroupEditorRefresh(); });
                i++;
            }
            for (; i < _grpEdMemberRows.Count; i++)
                _grpEdMemberRows[i].go.SetActive(false);
        }

        /// <summary>Lightweight state signature so the auto-refresh only rebuilds when data changed.</summary>
        internal string LoopGroupEditorSignature()
        {
            var sb = new StringBuilder(512);
            foreach (LoopGroupDefinition g in _loopGroups)
                sb.Append(g.id).Append(':').Append(g.name).Append(':').Append(g.enabled ? 1 : 0).Append(':').Append(g.colorHex).Append(';');
            sb.Append('|');
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                {
                    foreach (KeyValuePair<float, Keyframe> kv in interp.keyframes)
                        sb.Append(kv.Key.ToString("0.###")).Append('=').Append(kv.Value.value as string ?? "").Append(';');
                }
                else
                {
                    foreach (string t in interp.tags)
                        sb.Append(t).Append(';');
                    sb.Append(interp.enabled ? 'e' : 'd');
                }
                sb.Append('#');
            }
            sb.Append(_grpEdSelectedId);
            return sb.ToString();
        }

        private sealed class LoopGroupEditorUpdater : MonoBehaviour
        {
            private int _lastSig;
            private bool _hasSig;

            private void Update()
            {
                if ((Time.frameCount % 12) != 0)
                    return;
                if (_self == null || _self._grpEdWindow == null || _self._grpEdWindow.activeSelf == false)
                {
                    _hasSig = false;
                    return;
                }
                GameObject sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                if (sel != null && sel.GetComponentInParent<InputField>() != null)
                    return; // user is typing; do not rebuild under them
                int sig = _self.LoopGroupEditorSignature().GetHashCode();
                if (_hasSig && sig == _lastSig)
                    return;
                _lastSig = sig;
                _hasSig = true;
                _self.LoopGroupEditorRefresh();
            }
        }

        #endregion

        #region Keyframe Window Group Picker (multi-select)

        private readonly List<Toggle> _keyframeGroupToggles = new List<Toggle>();
        private GameObject _keyframeTagButtonsRoot;
        private Button _keyframeTagApplyBtn;
        private Button _keyframeTagClearBtn;
        private readonly Dictionary<int, bool> _pendingKfGroups = new Dictionary<int, bool>();
        private string _pendingKfSeedKey;
        private bool _kfGroupsApplyBlocked;
        private string _kfGroupsBlockMsg;

        /// <summary>Rebuilds the group picker inside the keyframe window. Multi-select with conflict blocking (D1-C).</summary>
        private void RebuildKeyframeTagSelectUI()
        {
            if (_keyframeTagSelectRoot == null)
                return;

            bool allLoopCfg = _selectedKeyframes.Count > 0 && _selectedKeyframes.All(k => k.Value.parent.IsLoopConfigTrack());
            _keyframeTagSelectRoot.gameObject.SetActive(allLoopCfg);
            if (_keyframeTagButtonsRoot != null)
                _keyframeTagButtonsRoot.gameObject.SetActive(allLoopCfg);
            if (allLoopCfg == false)
                return;

            EnsureKeyframeTagButtonsRow();

            List<LoopGroupDefinition> groups = _loopGroups.OrderBy(g => g.id).ToList();

            // reseed pending state when the selection changed
            string seedKey = string.Join(",", _selectedKeyframes.Select(k => k.Key.ToString("0.###")).ToArray());
            if (_pendingKfSeedKey != seedKey || _pendingKfGroups.Count == 0)
            {
                _pendingKfSeedKey = seedKey;
                _pendingKfGroups.Clear();
                foreach (LoopGroupDefinition g in ResolveMarkerGroups(_selectedKeyframes[0].Value.value))
                    _pendingKfGroups[g.id] = true;
            }

            GridLayoutGroup grid = _keyframeTagSelectRoot.GetComponent<GridLayoutGroup>();
            if (grid != null && (grid.cellSize.x < 140f || grid.cellSize.y < 28f))
                grid.cellSize = new Vector2(150f, 28f);

            if (groups.Count == 0)
            {
                _keyframeValueText.text = "(还没有循环组 — 点工具栏「Loop 组」按钮创建)";
                for (int i = 0; i < _keyframeGroupToggles.Count; i++)
                    _keyframeGroupToggles[i].gameObject.SetActive(false);
                if (_keyframeTagApplyBtn != null)
                    _keyframeTagApplyBtn.interactable = false;
                return;
            }
            if (_keyframeTagApplyBtn != null)
                _keyframeTagApplyBtn.interactable = true;

            // pool toggles
            while (_keyframeGroupToggles.Count < groups.Count)
            {
                Toggle t = UIUtility.CreateToggle("GrpToggle" + _keyframeGroupToggles.Count, _keyframeTagSelectRoot, "");
                GrpEdStyleToggle(t);
                _keyframeGroupToggles.Add(t);
            }

            for (int i = 0; i < _keyframeGroupToggles.Count; i++)
            {
                Toggle t = _keyframeGroupToggles[i];
                if (i >= groups.Count)
                {
                    t.gameObject.SetActive(false);
                    continue;
                }
                t.gameObject.SetActive(true);
                LoopGroupDefinition g = groups[i];
                bool pending;
                _pendingKfGroups.TryGetValue(g.id, out pending);

                Text label = t.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = g.name;
                    label.color = g.enabled ? GrpEdBrightTextColor : new Color(0.55f, 0.55f, 0.55f, 1f);
                }
                Image check = t.graphic as Image;
                if (check != null)
                    check.color = GrpEdBrighten(GetLoopGroupColor(g));

                t.onValueChanged.RemoveAllListeners();
                t.isOn = pending;
                GrpEdUpdateToggleVisual(t);
                Toggle toggleCopy = t;
                LoopGroupDefinition gCopy = g;
                t.onValueChanged.AddListener(v =>
                {
                    _pendingKfGroups[gCopy.id] = v;
                    GrpEdUpdateToggleVisual(toggleCopy);
                    EvaluateKeyframeGroupApply();
                });
            }

            EvaluateKeyframeGroupApply();

            // resize the grid area like the original implementation
            int cols = 2;
            int rows = Mathf.Max(1, (groups.Count + cols - 1) / cols);
            float height = rows * 28f + (rows - 1) * 4f + 8f;
            LayoutElement rootLe = _keyframeTagSelectRoot.GetComponent<LayoutElement>();
            if (rootLe != null)
            {
                rootLe.minHeight = height;
                rootLe.preferredHeight = height;
            }
            _keyframeTagSelectRoot.sizeDelta = new Vector2(_keyframeTagSelectRoot.sizeDelta.x, height);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_keyframeTagSelectRoot);
            RectTransform mainFieldsRt = _keyframeTagSelectRoot.parent as RectTransform;
            if (mainFieldsRt != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(mainFieldsRt);
        }

        private void EnsureKeyframeTagButtonsRow()
        {
            if (_keyframeTagButtonsRoot != null)
                return;
            Transform mainFields = _keyframeTagSelectRoot.parent;
            GameObject rowGo = new GameObject("TagSelectButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowGo.transform.SetParent(mainFields, false);
            rowGo.transform.SetSiblingIndex(_keyframeTagSelectRoot.GetSiblingIndex() + 1);

            RectTransform rowRt = (RectTransform)rowGo.transform;
            rowRt.anchorMin = new Vector2(0f, 1f);
            rowRt.anchorMax = new Vector2(1f, 1f);
            rowRt.pivot = new Vector2(0.5f, 1f);
            rowRt.sizeDelta = new Vector2(0f, 28f);

            HorizontalLayoutGroup hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            hlg.spacing = 6f;

            LayoutElement rowLe = rowGo.GetComponent<LayoutElement>();
            rowLe.minHeight = 28f;
            rowLe.preferredHeight = 28f;
            rowLe.flexibleWidth = 1f;

            _keyframeTagApplyBtn = UIUtility.CreateButton("Apply", rowGo.transform, "应用组");
            _keyframeTagClearBtn = UIUtility.CreateButton("Clear", rowGo.transform, "清空");
            GrpEdMarkNoTranslate(rowGo.transform);
            _keyframeTagApplyBtn.onClick.AddListener(ApplyKeyframeGroups);
            _keyframeTagClearBtn.onClick.AddListener(ClearKeyframeGroupSelection);
            _keyframeTagButtonsRoot = rowGo;
        }

        private void EvaluateKeyframeGroupApply()
        {
            _kfGroupsApplyBlocked = false;
            _kfGroupsBlockMsg = null;
            if (_keyframeTagApplyBtn == null)
                return;

            var enabledIds = _pendingKfGroups.Where(p => p.Value).Select(p => p.Key).ToList();
            if (enabledIds.Count > 1)
            {
                List<LoopGroupDefinition> sel = enabledIds.Select(GetLoopGroup).Where(g => g != null).ToList();
                for (int i = 0; i < sel.Count && _kfGroupsApplyBlocked == false; i++)
                {
                    for (int j = i + 1; j < sel.Count; j++)
                    {
                        if (GroupsConflict(sel[i], CollectGroupMarkers(sel[i].id), sel[j], CollectGroupMarkers(sel[j].id)))
                        {
                            _kfGroupsApplyBlocked = true;
                            _kfGroupsBlockMsg = "「" + sel[i].name + "」与「" + sel[j].name + "」激活区间重叠且共用成员轨 (同一轨道不能同时循环)";
                            break;
                        }
                    }
                }
            }

            Image img = _keyframeTagApplyBtn.targetGraphic as Image;
            if (img != null)
                img.color = _kfGroupsApplyBlocked ? new Color(0.65f, 0.2f, 0.2f, 0.95f) : new Color(0.2f, 0.45f, 0.3f, 0.95f);
        }

        private void ApplyKeyframeGroups()
        {
            if (_kfGroupsApplyBlocked)
            {
                ShowToast("已阻止: " + _kfGroupsBlockMsg);
                LoopLog("Blocked marker group selection: " + _kfGroupsBlockMsg);
                return;
            }
            List<int> ids = _pendingKfGroups.Where(p => p.Value).Select(p => p.Key).OrderBy(i => i).ToList();
            string v = MarkerValueForGroupIds(ids);
            int changed = 0;
            foreach (KeyValuePair<float, Keyframe> sel in _selectedKeyframes)
            {
                if (sel.Value.parent.IsLoopConfigTrack() == false)
                    continue;
                sel.Value.value = v;
                changed++;
            }
            _pendingKfSeedKey = null; // reseed from the new values on next rebuild
            LoopLog("Marker group set to [" + (ids.Count == 0 ? "无" : DescribeMarkerValueText(v)) + "] on " + changed + " keyframe(s)");
            ShowToast("标记分组: " + (ids.Count == 0 ? "(已清空)" : DescribeMarkerValueText(v)));
            UpdateKeyframeValueText();
            UpdateGrid();
            LoopGroupEditorRefresh();
        }

        private void ClearKeyframeGroupSelection()
        {
            List<int> keys = _pendingKfGroups.Keys.ToList();
            foreach (int k in keys)
                _pendingKfGroups[k] = false;
            for (int i = 0; i < _keyframeGroupToggles.Count; i++)
            {
                Toggle t = _keyframeGroupToggles[i];
                t.onValueChanged.RemoveAllListeners();
                t.isOn = false;
                GrpEdUpdateToggleVisual(t);
            }
            _pendingKfGroups.Clear();
            EvaluateKeyframeGroupApply();
            // rewire toggle listeners without reseeding
            List<LoopGroupDefinition> groups = _loopGroups.OrderBy(g => g.id).ToList();
            for (int i = 0; i < Mathf.Min(_keyframeGroupToggles.Count, groups.Count); i++)
            {
                Toggle t = _keyframeGroupToggles[i];
                LoopGroupDefinition gCopy = groups[i];
                t.onValueChanged.AddListener(v =>
                {
                    _pendingKfGroups[gCopy.id] = v;
                    EvaluateKeyframeGroupApply();
                });
            }
        }

        #endregion
    }
}
