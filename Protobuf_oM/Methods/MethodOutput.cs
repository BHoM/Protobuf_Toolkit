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

using System.Collections.Generic;
using System.ComponentModel;
using BH.oM.Base;

namespace BH.oM.Adapters.Protobuf.Methods
{
    [Description("An output of a BHoM method: its return value, or one item of a returned Output<...>.")]
    public class MethodOutput : IObject
    {
        /***************************************************/
        /**** Properties                                ****/
        /***************************************************/

        [Description("Name of the output, from its Output or MultiOutput attribute.")]
        public virtual string Name { get; set; } = "";

        [Description("Full name of the C# type of the output, with generic arguments in angle brackets.")]
        public virtual string Type { get; set; } = "";

        [Description("Description of the output, from its Output or MultiOutput attribute. Null if it has none.")]
        public virtual string Description { get; set; } = "";

        [Description("Full names of the protobuf messages the google.protobuf.Any of each item of the MethodValue can hold, for example bhom.geometry.Point or google.protobuf.DoubleValue. \n" +
            "One name for a concrete type, one per implementation for an interface or base class, and google.protobuf.Any when any BHoM message or wrapper is possible. \n" +
            "Empty if the type has no protobuf definition, so the output is left out.")]
        public virtual List<string> ProtoTypes { get; set; } = new List<string>();

        [Description("True if the output is a collection: the MethodValue then has IsList set, and one item per element.")]
        public virtual bool IsList { get; set; } = false;

        [Description("For an enum, the names of its values. They are returned as google.protobuf.StringValue.")]
        public virtual List<string> AllowedValues { get; set; } = new List<string>();

        [Description("For a physical quantity, its name and SI unit, for example Length [m]. Values are always in SI units. Null if the value is not a quantity.")]
        public virtual string Quantity { get; set; } = "";

        /***************************************************/
    }
}
