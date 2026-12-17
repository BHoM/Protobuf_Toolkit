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
    [Description("Describes a BHoM method a method server can run: where it is defined, what it takes and what it returns.")]
    public class MethodDefinition : IObject
    {
        /***************************************************/
        /**** Properties                                ****/
        /***************************************************/

        [Description("Name of the method, for example Length.")]
        public virtual string Name { get; set; } = "";

        [Description("Full name of the class defining the method, for example BH.Engine.Geometry.Query.")]
        public virtual string DeclaringType { get; set; } = "";

        [Description("Name of the assembly defining the method, for example Geometry_Engine.")]
        public virtual string Assembly { get; set; } = "";

        [Description("Description of the method, from its Description attribute. Null if it has none.")]
        public virtual string Description { get; set; } = "";

        [Description("True if the method is an extension method, so it can also be run by name on its first input.")]
        public virtual bool IsExtensionMethod { get; set; } = false;

        [Description("True if every required input can be sent, i.e. has protobuf types. A method with a required input that has none can only be run with null for it.")]
        public virtual bool IsCallable { get; set; } = true;

        [Description("Inputs of the method, in order.")]
        public virtual List<MethodInput> Inputs { get; set; } = new List<MethodInput>();

        [Description("Outputs of the method: one for a method returning a single value, one per item for a method returning Output<...>, none for a method returning nothing.")]
        public virtual List<MethodOutput> Outputs { get; set; } = new List<MethodOutput>();

        /***************************************************/
    }
}
