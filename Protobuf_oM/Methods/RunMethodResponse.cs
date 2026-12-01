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
    [Description("The result of running a BHoM method, in answer to a RunMethodRequest.")]
    public class RunMethodResponse : IObject
    {
        /***************************************************/
        /**** Properties                                ****/
        /***************************************************/

        [Description("True if a method was found and ran without throwing an exception.")]
        public virtual bool Success { get; set; } = false;

        [Description("The outputs of the method: one for a single return value, one per item of a returned Output<...>, none for a method returning nothing.")]
        public virtual List<MethodValue> Outputs { get; set; } = new List<MethodValue>();

        [Description("Errors recorded while finding or running the method.")]
        public virtual List<string> Errors { get; set; } = new List<string>();

        [Description("Warnings recorded while running the method.")]
        public virtual List<string> Warnings { get; set; } = new List<string>();

        /***************************************************/
    }
}
