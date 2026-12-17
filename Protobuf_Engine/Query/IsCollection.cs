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
using System.ComponentModel;
using System.Linq;
using BH.oM.Base.Attributes;

namespace BH.Engine.Adapters.Protobuf
{
    public static partial class Query
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        [Description("Checks whether a type is a collection, written as a repeated field. Strings are not collections, and a two dimensional array is a collection of rows.")]
        [Input("type", "The type to check.")]
        [Input("itemType", "Type of the items of the collection, or object if the type is not a collection.")]
        [Output("isCollection", "True if the type is an array or implements IEnumerable<>, and is not a string.")]
        public static bool IsCollection(this Type type, out Type itemType)
        {
            itemType = typeof(object);
            if (type == null || type == typeof(string))
                return false;

            if (type.IsArray)
            {
                itemType = type.GetArrayRank() == 2 ? type.GetElementType().MakeArrayType() : type.GetElementType();
                return true;
            }

            Type enumerable = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)
                ? type
                : type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));

            if (enumerable == null)
                return false;

            itemType = enumerable.GetGenericArguments()[0];
            return true;
        }

        /***************************************************/
    }
}
