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

        [Description("Checks whether a type is a dictionary, written as a protobuf map or as a list of key/value entries.")]
        [Input("type", "The type to check.")]
        [Input("keyType", "Type of the keys of the dictionary, or object if the type is not a dictionary.")]
        [Input("valueType", "Type of the values of the dictionary, or object if the type is not a dictionary.")]
        [Output("isDictionary", "True if the type is or implements IDictionary<,>.")]
        public static bool IsDictionary(this Type type, out Type keyType, out Type valueType)
        {
            keyType = valueType = typeof(object);
            if (type == null)
                return false;

            Type dictionary = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IDictionary<,>)
                ? type
                : type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDictionary<,>));

            if (dictionary == null)
                return false;

            keyType = dictionary.GetGenericArguments()[0];
            valueType = dictionary.GetGenericArguments()[1];
            return true;
        }

        /***************************************************/
    }
}
