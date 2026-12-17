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

namespace BH.oM.Adapters.Protobuf
{
    [Description("Names and field numbers that the generated .proto files and the protobuf writer and reader have to agree on.")]
    public static class Constants
    {
        /***************************************************/
        /**** Unions                                    ****/
        /***************************************************/

        [Description("Name of the oneof that holds the implementations of an interface or abstract class.")]
        public const string UnionOneofName = "value";

        [Description("Field number of the google.protobuf.Any slot in a union, used for implementations without a typed slot.")]
        public const int OtherFieldNumber = 50000;

        /***************************************************/
        /**** Helper messages                           ****/
        /***************************************************/

        [Description("Field number of the repeated items of the message wrapping an inner collection, e.g. a row of a two dimensional array.")]
        public const int ItemsFieldNumber = 1;

        [Description("Field number of the key of a dictionary entry. The same as in a protobuf map entry.")]
        public const int KeyFieldNumber = 1;

        [Description("Field number of the value of a dictionary entry. The same as in a protobuf map entry.")]
        public const int ValueFieldNumber = 2;

        [Description("Field number of the first item of a tuple. The following items take the following numbers.")]
        public const int FirstTupleItemNumber = 1;

        /***************************************************/
        /**** google.protobuf.Any                       ****/
        /***************************************************/

        [Description("Full name of the protobuf message that holds a value of any type.")]
        public const string AnyMessageName = "google.protobuf.Any";

        [Description("Prefix of the type url of a google.protobuf.Any, followed by the full name of the message it holds.")]
        public const string TypeUrlPrefix = "type.googleapis.com/";

        /***************************************************/
        /**** BHoM types                                ****/
        /***************************************************/

        [Description("Full name of the BHoM collection of fragments, written as a repeated field of fragments rather than as a dictionary.")]
        public const string FragmentSetName = "BH.oM.Base.FragmentSet";

        /***************************************************/
        /**** Options                                   ****/
        /***************************************************/

        [Description("Separator between the member and the field number in the reserved_member option of a message, as in Name=12.")]
        public const char ReservedMemberSeparator = '=';

        /***************************************************/
    }
}
