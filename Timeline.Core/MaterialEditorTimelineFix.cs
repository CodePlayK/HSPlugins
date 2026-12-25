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
    /// root has no number in its name the result is not a path relative to the character, the
    /// lookup returns null and the value getter throws. Timeline then keeps an empty track that
    /// refuses keyframes, and because empty tracks are never written on save the track also
    /// disappears after reloading the scene.
    ///
    /// This patch resolves the stored path against the character root instead: every trailing
    /// part of the path is tried in turn, with a unique name match as the last resort. It leaves
    /// other (item/projector/global) cases untouched and does nothing when MaterialEditor is not
    /// installed or has a different internal layout.
    /// </summary>
    internal static class MaterialEditorTimelineFix
    {
        private static Type _materialInfoType;
        private static Type _projectorInfoType;
        private static FieldInfo _materialGameObjectPath;
        private static FieldInfo _materialSubPath;
        private static FieldInfo _projectorGameObjectPath;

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
                        Patch(harmony, _materialInfoType, nameof(MaterialInfo_GetGameObject_Prefix));
                        Timeline.Logger.LogMessage("MaterialEditor timeline path fix applied (materials)");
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
                        Patch(harmony, _projectorInfoType, nameof(ProjectorInfo_GetGameObject_Prefix));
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
        private static void Patch(HarmonyInstance harmony, Type type, string prefixName)
#elif BEPINEX
        private static void Patch(Harmony harmony, Type type, string prefixName)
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
            string fullPath = ReadString(__instance, _materialGameObjectPath);
            string subPath = ReadString(__instance, _materialSubPath);
            __result = Resolve(oci, fullPath, subPath);
            return false;
        }

        private static bool ProjectorInfo_GetGameObject_Prefix(object __instance, ObjectCtrlInfo oci, ref GameObject __result)
        {
            string fullPath = ReadString(__instance, _projectorGameObjectPath);
            __result = Resolve(oci, fullPath, null);
            return false;
        }

        private static string ReadString(object instance, FieldInfo field)
        {
            if (instance == null || field == null)
                return null;
            return field.GetValue(instance) as string;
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
