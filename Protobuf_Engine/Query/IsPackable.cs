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
using BH.oM.Base.Attributes;

namespace BH.Engine.Adapters.Protobuf
{
    public static partial class Query
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        [Description("Checks whether values of a type are encoded as a varint, fixed32 or fixed64: numbers, bools and the enums of the oM. Only these can be packed in a repeated field.")]
        [Input("type", "The type to check. A nullable type is checked for its underlying type.")]
        [Output("isPackable", "True if values of the type can be packed in a repeated field.")]
        public static bool IsPackable(this Type type)
        {
            if (type == null)
                return false;

            string protoType = type.ProtoScalarType();
            return (protoType != null && m_PackableTypes.Contains(protoType)) || (Nullable.GetUnderlyingType(type) ?? type).IsProtoEnum();
        }

        /***************************************************/
        /**** Private Fields                            ****/
        /***************************************************/

        private static readonly HashSet<string> m_PackableTypes = new HashSet<string> { "bool", "double", "float", "int32", "int64", "uint32", "uint64", "fixed32" };

        /***************************************************/
    }
}
