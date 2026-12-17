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
    [Description("Asks a method server to run a BHoM method. \n" +
        "Give the declaring type and the input types of a MethodDefinition to pick one method exactly. \n" +
        "With a name only, the server runs the extension method of that name that matches the type of the first input.")]
    public class RunMethodRequest : IObject
    {
        /***************************************************/
        /**** Properties                                ****/
        /***************************************************/

        [Description("Name of the method to run, for example Length.")]
        public virtual string Name { get; set; } = "";

        [Description("Full name of the class defining the method, as in MethodDefinition.DeclaringType. Leave out, or leave empty, to run an extension method on the first input.")]
        public virtual string DeclaringType { get; set; } = "";

        [Description("Types of the inputs, as in MethodInput.Type, to pick one overload. Leave empty to pick the first overload the inputs fit.")]
        public virtual List<string> InputTypes { get; set; } = new List<string>();

        [Description("The inputs, in order. Optional inputs at the end can be left out to use their default values.")]
        public virtual List<MethodValue> Inputs { get; set; } = new List<MethodValue>();

        /***************************************************/
    }
}
