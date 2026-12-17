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

using System.ComponentModel;
using BH.oM.Base.Attributes;
using Google.Protobuf.Reflection;

namespace BH.Engine.Adapters.Protobuf
{
    public static partial class Query
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        [Description("Checks whether the values of a repeated field are packed: proto3 packs numbers, bools and enums unless the field is declared with [packed = false].\n" +
            "Not FieldDescriptor.IsPacked, as Google.Protobuf 3.29 returns false for any field with other options, e.g. (.bhom.field_info).")]
        [Input("field", "The field to check.")]
        [Output("isPacked", "True if the values of the field are packed.")]
        public static bool IsPacked(this FieldDescriptor field)
        {
            if (field == null || !field.IsRepeated || field.IsMap)
                return false;

            if (field.FieldType == FieldType.String || field.FieldType == FieldType.Bytes || field.FieldType == FieldType.Message || field.FieldType == FieldType.Group)
                return false;

            FieldOptions options = field.ToProto().Options;
            return options == null || !options.HasPacked || options.Packed;
        }

        /***************************************************/
    }
}
