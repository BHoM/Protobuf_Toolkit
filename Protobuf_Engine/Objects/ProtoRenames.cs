/*
 * This file is part of the Buildings and Habitats object Model (BHoM)
 * Copyright (c) 2015 - 2026, the respective contributors. All rights reserved.
 *
 * Each contributor holds copyright over their respective contributions.
 * The project versioning (Git) records all such contribution source information.
 *
 *
 * The BHoM is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Lesser General Public License as published by
 * the Free Software Foundation, either version 3.0 of the License, or
 * (at your option) any later version.
 *
 * The BHoM is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
 * GNU Lesser General Public License for more details.
 *
 * You should have received a copy of the GNU Lesser General Public License
 * along with this code. If not, see <https://www.gnu.org/licenses/lgpl-3.0.html>.
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Converter = BH.Engine.Versioning.Objects.Converter;
using BH.oM.Base;

namespace BH.Engine.Adapters.Protobuf.Objects
{
    // Carries field numbers over type, namespace and property renames recorded in the BHoM versioning upgrades,
    // so a renamed or moved C# type keeps the numbers (and union slots) of its old name.
    internal static class ProtoRenames
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        // Rewrites the C# names in a field number registry to their current names. Upgrades are applied in version order,
        // from the version the registry was generated from (all of them when unknown) up to the BHoM version loaded.
        // A name that is still a loaded C# type, or a property still on its type, is never renamed. A renamed entry whose
        // new name already has a number keeps its old name, so its number stays reserved rather than being reused.
        // Returns the renames carried over, as "old -> new".
        public static List<string> Apply(Dictionary<string, Dictionary<string, int>> registry, string fromVersion)
        {
            List<string> applied = new List<string>();
            if (registry == null || registry.Count == 0)
                return applied;

            Dictionary<string, Type> current = LoadedTypes();
            foreach (string version in UpgradeVersions(fromVersion))
            {
                Converter converter = BH.Engine.Versioning.Query.Converter(version);
                if (converter == null || (converter.ToNewType.Count == 0 && converter.ToNewProperty.Count == 0))
                    continue;

                ApplyVersion(registry, converter, current, applied);
            }

            return applied.Distinct().ToList();
        }

        /***************************************************/
        /**** Private Methods                           ****/
        /***************************************************/

        private static void ApplyVersion(Dictionary<string, Dictionary<string, int>> registry, Converter converter, Dictionary<string, Type> current, List<string> applied)
        {
            foreach (string owner in registry.Keys.ToList())
            {
                Dictionary<string, int> numbers = registry[owner];

                // Members: implementation types of unions, property names otherwise.
                foreach (string member in numbers.Keys.ToList())
                {
                    string renamed = member.Contains('.') ? RenameTypes(member, converter, current) : RenameProperty(owner, member, converter, current);
                    if (renamed == member || numbers.ContainsKey(renamed))
                        continue;

                    numbers[renamed] = numbers[member];
                    numbers.Remove(member);
                    applied.Add(member.Contains('.') ? $"{member} -> {renamed}" : $"{owner}.{member} -> {renamed}");
                }

                string newOwner = RenameTypes(owner, converter, current);
                if (newOwner == owner)
                    continue;

                if (!registry.TryGetValue(newOwner, out Dictionary<string, int> existing))
                {
                    registry[newOwner] = numbers;
                    registry.Remove(owner);
                }
                else
                {
                    // Both names have numbers, e.g. after a generation that did not follow the rename: keep the new ones,
                    // and add the old ones only where neither the member nor the number is taken.
                    foreach (KeyValuePair<string, int> kvp in numbers.Where(n => !existing.ContainsKey(n.Key) && !existing.ContainsValue(n.Value)).ToList())
                    {
                        existing[kvp.Key] = kvp.Value;
                        numbers.Remove(kvp.Key);
                    }
                    if (numbers.Count == 0)
                        registry.Remove(owner);
                }
                applied.Add($"{owner} -> {newOwner}");
            }
        }

        /***************************************************/

        // Renames every full type name in a name, including the arguments of generic type names.
        private static string RenameTypes(string name, Converter converter, Dictionary<string, Type> current)
        {
            return m_FullName.Replace(name, m => RenameType(m.Value, converter, current));
        }

        /***************************************************/

        private static string RenameType(string name, Converter converter, Dictionary<string, Type> current)
        {
            if (current.ContainsKey(name))
                return name;

            if (converter.ToNewType.TryGetValue(name, out string renamed) && !string.IsNullOrEmpty(renamed))
                return renamed;

            // Namespace renames are held with the type renames: use the longest namespace the name is in.
            string ns = converter.ToNewType.Keys
                .Where(k => name.StartsWith(k + ".", StringComparison.Ordinal) && !string.IsNullOrEmpty(converter.ToNewType[k]))
                .OrderByDescending(k => k.Length)
                .FirstOrDefault();
            return ns == null ? name : converter.ToNewType[ns] + name.Substring(ns.Length);
        }

        /***************************************************/

        private static string RenameProperty(string owner, string property, Converter converter, Dictionary<string, Type> current)
        {
            // The upgrades name the property by its type before or after the type itself was renamed.
            string newOwner = RenameTypes(owner, converter, current);
            if (current.TryGetValue(newOwner, out Type type) && type.GetProperty(property) != null)
                return property;

            foreach (string name in new[] { owner, newOwner }.Distinct())
            {
                if (converter.ToNewProperty.TryGetValue(name + "." + property, out string renamed) && !string.IsNullOrEmpty(renamed))
                    return renamed.Substring(renamed.LastIndexOf('.') + 1);
            }
            return property;
        }

        /***************************************************/

        // Versions with installed upgrades, as major.minor, from a version up to the BHoM version loaded, in order.
        private static List<string> UpgradeVersions(string fromVersion)
        {
            Version from = Version.TryParse(fromVersion ?? "", out Version parsed) ? parsed : new Version(0, 0);
            Version loaded = typeof(IObject).Assembly.GetName().Version;
            Version to = new Version(loaded.Major, loaded.Minor);

            string folder = BH.Engine.Base.Query.BHoMFolderUpgrades();
            if (!Directory.Exists(folder))
                return new List<string>();

            return Directory.GetFiles(folder, "v*.json", SearchOption.AllDirectories)
                .Select(f => m_UpgradeFile.Match(Path.GetFileName(f)))
                .Where(m => m.Success)
                .Select(m => int.Parse(m.Groups[1].Value))
                .Select(n => new Version(n / 10, n % 10))
                .Where(v => v >= from && v <= to)
                .Distinct()
                .OrderBy(v => v)
                .Select(v => $"{v.Major}.{v.Minor}")
                .ToList();
        }

        /***************************************************/

        private static Dictionary<string, Type> LoadedTypes()
        {
            Dictionary<string, Type> types = new Dictionary<string, Type>();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic))
            {
                Type[] defined;
                try
                {
                    defined = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    defined = e.Types.Where(t => t != null).ToArray();
                }
                catch
                {
                    continue;
                }

                foreach (Type type in defined.Where(t => t.FullName != null))
                    types[type.FullName] = type;
            }
            return types;
        }

        /***************************************************/
        /**** Private Fields                            ****/
        /***************************************************/

        // Dotted names, such as BH.oM.Structure.Elements.Bar inside BH.oM.Base.BHoMGroup`1[[BH.oM.Structure.Elements.Bar, Structure_oM, ...]].
        private static readonly Regex m_FullName = new Regex(@"[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)+", RegexOptions.Compiled);

        // Installed upgrade files are named after the version, e.g. v93.json for 9.3 and v100.json for 10.0.
        private static readonly Regex m_UpgradeFile = new Regex(@"^v(\d+)\.json$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /***************************************************/
    }
}
