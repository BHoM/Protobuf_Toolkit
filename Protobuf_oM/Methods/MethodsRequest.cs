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

namespace BH.oM.Adapters.Protobuf.Methods
{
    [Description("Asks a method server for the BHoM methods it can run.")]
    public class MethodsRequest : IObject
    {
        /***************************************************/
        /**** Properties                                ****/
        /***************************************************/

        [Description("Words to search for, ignoring case, for example closest point line. Only methods whose name, declaring type or description contains every word are returned. \n" +
            "The best matches come first: words found in the name count most. Leave empty to get all methods.")]
        public virtual string Filter { get; set; } = "";

        [Description("If true, each method only has its name, declaring type, the first sentence of its description, and the names and types of its inputs and outputs, with whether each input is optional. The other text fields are left out (null). \n" +
            "This keeps a search small: ask again with a narrower filter for the full definitions.")]
        public virtual bool Compact { get; set; } = false;

        [Description("Largest number of methods to return, best matches first. 0 returns all matches.")]
        public virtual int MaxCount { get; set; } = 0;

        /***************************************************/
    }
}
