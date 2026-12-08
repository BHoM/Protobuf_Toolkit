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
using BH.oM.Base;

namespace BH.oM.Adapters.Protobuf
{
    [Description("Records how a property typed as an interface or abstract class, with implementations in other assemblies, was handled during generation.")]
    public class PropertyResolution : IObject
    {
        /***************************************************/
        /**** Properties                                ****/
        /***************************************************/

        [Description("Full name of the C# type that owns the property.")]
        public virtual string TypeName { get; set; } = "";

        [Description("Name of the property.")]
        public virtual string PropertyName { get; set; } = "";

        [Description("Full name of the interface or abstract class the property is typed as.")]
        public virtual string UnionTypeName { get; set; } = "";

        [Description("How the property was handled.")]
        public virtual UnionResolution Resolution { get; set; } = UnionResolution.Undefined;

        /***************************************************/
    }
}
