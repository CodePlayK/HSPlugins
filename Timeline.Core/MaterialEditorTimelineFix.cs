using Studio;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
#if IPA
using Harmony;
#elif BEPINEX
using HarmonyLib;
#endif

namespace Timeline
{
    /// <summary>
    /// MaterialEditor keeps the object a track belongs to as a scene path and, when the track is
    /// used, turns that path back into a GameObject by cutting everything up to the first digit
    /// (".*?\d+"). That only works for objects named like "Character (1)". For characters whose
    /// root path contains digits earlier (for example "CommonSpace/.../F1/FULL/chaF_001") the
    /// result is not a path relative to the character:
    ///   - GetGameObject throws, so no keyframe can be added;
    ///   - the integrity check that Timeline runs on every interpolation (i.e. as soon as the
    ///     playhead is dragged) fails and Timeline silently deletes the track.
    ///
    /// This patch resolves the stored path against the character root instead (every trailing
    /// part of the path is tried, with a unique name match as the last resort), repairs the
    /// cached subPath field once resolved, and replaces MaterialEditor's integrity check with the
    /// same resolution. It leaves item/projector cases untouched and does nothing when
    /// MaterialEditor is not installed or has a different internal layout.
    /// </summary>
    internal static class MaterialEditorTimelineFix
    {
        private static Type _materialInfoType;
        private static Type _projectorInfoType;
        private static FieldInfo _materialGameObjectPath;
        private static FieldInfo _materialSubPath;
        private static FieldInfo _projectorGameObjectPath;
        private static MethodInfo _materialCheckIntegrity;

        internal static bool Applied { get; private set; }

#if IPA
        internal static bool TryPatch(HarmonyInstance harmony)
#elif BEPINEX
        internal static bool TryPatch(Harmony harmony)
#endif
        {
            if (Applied)
                return true;
            if (harmony == null)
                return false;
            try
            {
                _materialInfoType = FindType("MaterialEditorAPI.TimelineCompatibilityHelper+MaterialInfo");
                _projectorInfoType = FindType("MaterialEditorAPI.TimelineCompatibilityHelper+ProjectorInfo");
                if (_materialInfoType == null && _projectorInfoType == null)
                {
                    Timeline.Logger.LogMessage("MaterialEditor timeline fix: MaterialEditor timeline types not loaded yet");
                    return false;
                }

                if (_materialInfoType != null)
                {
                    _materialGameObjectPath = GetField(_materialInfoType, "gameObjectPath");
                    _materialSubPath = GetField(_materialInfoType, "subPath");
                    if (_materialGameObjectPath == null || _materialSubPath == null)
                    {
                        _materialInfoType = null;
                    }
                    else
                    {
                        PatchGetGameObject(harmony, _materialInfoType, nameof(MaterialInfo_GetGameObject_Prefix));
                        Timeline.Logger.LogMessage("MaterialEditor timeline path fix applied (materials)");

                        foreach (MethodInfo m in _materialInfoType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                        {
                            if (m.Name == "CheckIntegrity" && m.GetParameters().Length == 1)
                            {
                                _materialCheckIntegrity = m;
                                break;
                            }
                        }

                        MethodInfo staticCheckIntegrity = null;
                        Type helperType = _materialInfoType.DeclaringType;
                        if (helperType != null)
                        {
                            foreach (MethodInfo m in helperType.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                            {
                                if (m.Name == "CheckIntegrity" && m.GetParameters().Length == 5)
                                {
                                    staticCheckIntegrity = m;
                                    break;
                                }
                            }
                        }

                        if (staticCheckIntegrity != null)
                        {
                            PatchMethod(harmony, staticCheckIntegrity, nameof(CheckIntegrity_Prefix));
                            Timeline.Logger.LogMessage("MaterialEditor timeline integrity fix applied");
                        }
                        else
                        {
                            Timeline.Logger.LogWarning("MaterialEditor timeline integrity check not found, tracking may still drop on interpolation");
                        }
                    }
                }

                if (_projectorInfoType != null)
                {
                    _projectorGameObjectPath = GetField(_projectorInfoType, "gameObjectPath");
                    if (_projectorGameObjectPath == null)
                    {
                        _projectorInfoType = null;
                    }
                    else
                    {
                        PatchGetGameObject(harmony, _projectorInfoType, nameof(ProjectorInfo_GetGameObject_Prefix));
                        Timeline.Logger.LogMessage("MaterialEditor timeline path fix applied (projectors)");
                    }
                }

                Applied = _materialInfoType != null || _projectorInfoType != null;
                return Applied;
            }
            catch (Exception e)
            {
                Timeline.Logger.LogWarning("MaterialEditor timeline path fix could not be applied\n" + e);
                _materialInfoType = null;
                _projectorInfoType = null;
                Applied = false;
                return false;
            }
        }

#if IPA
        private static void PatchGetGameObject(HarmonyInstance harmony, Type type, string prefixName)
#elif BEPINEX
        private static void PatchGetGameObject(Harmony harmony, Type type, string prefixName)
#endif
        {
            MethodInfo target = null;
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (method.Name == "GetGameObject" && method.GetParameters().Length == 1)
                {
                    target = method;
                    break;
                }
            }
            if (target == null)
                throw new MissingMethodException(type.FullName + ".GetGameObject(ObjectCtrlInfo)");
            PatchMethod(harmony, target, prefixName);
        }

#if IPA
        private static void PatchMethod(HarmonyInstance harmony, MethodInfo target, string prefixName)
#elif BEPINEX
        private static void PatchMethod(Harmony harmony, MethodInfo target, string prefixName)
#endif
        {
            MethodInfo prefix = typeof(MaterialEditorTimelineFix).GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic);
            harmony.Patch(target, new HarmonyMethod(prefix));
        }

        private static Type FindType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = null;
                try
                {
                    type = assemblies[i].GetType(fullName, false);
                }
                catch
                {
                    // ignored, a broken assembly should not hide the others
                }
                if (type != null)
                    return type;
            }
            return null;
        }

        private static FieldInfo GetField(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }

        private static bool MaterialInfo_GetGameObject_Prefix(object __instance, ObjectCtrlInfo oci, ref GameObject __result)
        {
            __result = ResolveAndRepair(__instance, oci);
            return false;
        }

        private static GameObject ResolveAndRepair(object parameter, ObjectCtrlInfo oci)
        {
            string fullPath = ReadString(parameter, _materialGameObjectPath);
            string subPath = ReadString(parameter, _materialSubPath);
            GameObject resolved = Resolve(oci, fullPath, subPath);
            if (resolved != null && _materialSubPath != null)
            {
                OCIChar character = oci as OCIChar;
                if (character != null && character.charInfo != null && character.charInfo.transform != null)
                {
                    string relative = GetRelativePath(character.charInfo.transform, resolved.transform);
                    if (relative != null && relative != subPath)
                        _materialSubPath.SetValue(parameter, relative);
                }
            }
            return resolved;
        }

        private static bool ProjectorInfo_GetGameObject_Prefix(object __instance, ObjectCtrlInfo oci, ref GameObject __result)
        {
            string fullPath = ReadString(__instance, _projectorGameObjectPath);
            __result = Resolve(oci, fullPath, null);
            return false;
        }

        /// <summary>
        /// Replaces MaterialEditorAPI.TimelineCompatibilityHelper.CheckIntegrity(ObjectCtrlInfo,
        /// MaterialInfo, object, object, ItemInfo.RowItemType). Called on every interpolation;
        /// returning false makes Timeline add the track to its delete list.
        /// </summary>
        private static bool CheckIntegrity_Prefix(object __0, object __1, object __4, ref bool __result)
        {
            __result = CheckIntegrityCore(__0 as ObjectCtrlInfo, __1, __4);
            return false;
        }

        private static bool CheckIntegrityCore(ObjectCtrlInfo oci, object parameter, object rowType)
        {
            if (oci == null || parameter == null)
                return false;

            OCIItem item = oci as OCIItem;
            if (item != null && (item.objectItem == null || item.objectItem.transform == null))
                return false;

            OCIChar character = oci as OCIChar;
            if (character != null)
            {
                if (character.charInfo == null || character.charInfo.transform == null)
                    return false;
                if (ResolveAndRepair(parameter, oci) == null)
                    return false;
            }

            if (_materialCheckIntegrity == null)
                return true;
            try
            {
                object result = _materialCheckIntegrity.Invoke(parameter, new object[] { rowType });
                return result is bool && (bool)result;
            }
            catch (Exception e)
            {
                Timeline.Logger.LogWarning("MaterialEditor timeline integrity check failed\n" + e);
                return false;
            }
        }

        private static string ReadString(object instance, FieldInfo field)
        {
            if (instance == null || field == null)
                return null;
            return field.GetValue(instance) as string;
        }

        private static string GetRelativePath(Transform root, Transform target)
        {
            if (root == null || target == null)
                return null;
            if (root == target)
                return "";
            List<string> parts = new List<string>();
            Transform t = target;
            while (t != null && t != root)
            {
                parts.Add(t.name);
                t = t.parent;
            }
            if (t != root)
                return null;
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        private static GameObject Resolve(ObjectCtrlInfo oci, string fullPath, string subPath)
        {
            if (oci == null)
                return null;

            OCIItem item = oci as OCIItem;
            if (item != null)
                return item.objectItem;

            OCIChar character = oci as OCIChar;
            if (character == null || character.charInfo == null)
                return null;

            Transform root = character.charInfo.transform;
            if (root == null)
                return null;

            if (string.IsNullOrEmpty(subPath) == false)
            {
                Transform direct = root.Find(subPath);
                if (direct != null)
                    return direct.gameObject;
            }

            if (string.IsNullOrEmpty(fullPath) == false)
            {
                string[] parts = fullPath.Split('/');

                // The stored path starts at the scene root, so drop as many leading parts as needed
                // until what is left starts inside the character.
                for (int start = 0; start < parts.Length; start++)
                {
                    if (string.IsNullOrEmpty(parts[start]))
                        continue;
                    string relative = string.Join("/", parts, start, parts.Length - start);
                    Transform found = root.Find(relative);
                    if (found != null)
                        return found.gameObject;
                }

                // Last resort: a single object with that name anywhere under the character.
                string leaf = parts[parts.Length - 1];
                if (leaf.EndsWith("(Clone)", StringComparison.Ordinal))
                    leaf = leaf.Substring(0, leaf.Length - "(Clone)".Length).Trim();
                Transform match = null;
                foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
                {
                    if (string.Equals(candidate.name, leaf, StringComparison.Ordinal) == false)
                        continue;
                    if (match != null)
                        return null; // ambiguous, don't guess
                    match = candidate;
                }
                if (match != null)
                    return match.gameObject;
            }

            return null;
        }
    }
}
