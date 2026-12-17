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

        [Description("First field number of the properties of a type that are not IBHoMObject properties.\n" +
            "Geometry types never implement IBHoMObject, so they have no IBHoMObject properties and start at 1. " +
            "Every other type starts at 10, keeping 1 to 5 for the IBHoMObject properties and 6 to 9 free.")]
        [Input("type", "The type to get the first field number of.")]
        [Output("number", "Field number of the first property that is not an IBHoMObject property.")]
        public static int FirstPropertyNumber(this Type type)
        {
            if (type == null)
                return 10;

            bool isGeometry = type.GetInterfaces().Any(i => i.FullName == "BH.oM.Geometry.IGeometry");
            bool isBHoMObject = type.GetInterfaces().Any(i => i.FullName == "BH.oM.Base.IBHoMObject");
            return isGeometry && !isBHoMObject ? 1 : 10;
        }

        /***************************************************/
    }
}
