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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using BH.oM.Base.Attributes;

namespace BH.Engine.Adapters.Protobuf
{
    public static partial class Query
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        [Description("Properties of a type that are written to protobuf, in field number order: the IBHoMObject properties first, then the order of declaration.")]
        [Input("type", "The type to get the properties of.")]
        [Output("properties", "Public instance properties with a getter and without index parameters, in field number order.")]
        public static List<PropertyInfo> ProtoProperties(this Type type)
        {
            if (type == null)
                return new List<PropertyInfo>();

            return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetIndexParameters().Length == 0 && p.GetGetMethod() != null)
                .OrderBy(p => p.Name.BasePropertyIndex() >= 0 ? p.Name.BasePropertyIndex() : 100)
                .ThenBy(p => p.MetadataToken)
                .ToList();
        }

        /***************************************************/

        [Description("Properties of a type that are written to protobuf, by name. A property hidden with 'new' in a subclass appears once, as in the generated message: the first in field number order.")]
        [Input("type", "The type to get the properties of.")]
        [Output("properties", "Properties written to protobuf, by name.")]
        public static Dictionary<string, PropertyInfo> ProtoPropertiesByName(this Type type)
        {
            if (type == null)
                return new Dictionary<string, PropertyInfo>();

            return m_PropertiesByName.GetOrAdd(type, t => t.ProtoProperties()
                .GroupBy(p => p.Name)
                .ToDictionary(g => g.Key, g => g.First()));
        }

        /***************************************************/
        /**** Private Fields                            ****/
        /***************************************************/

        private static readonly ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>> m_PropertiesByName = new ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>>();

        /***************************************************/
    }
}
