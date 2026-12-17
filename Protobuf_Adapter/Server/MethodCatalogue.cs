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
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BH.Engine.Adapters.Protobuf;
using BH.Engine.Reflection;
using BH.oM.Adapters.Protobuf.Methods;
using BH.oM.Base;
using BH.oM.Base.Attributes;
using BH.oM.Quantities.Attributes;

namespace BH.Adapter.Protobuf
{
    // The BHoM methods the server can run, with their definitions. Built once, on first use, from the methods loaded at that time.
    internal static class MethodCatalogue
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        public static List<Entry> Entries()
        {
            return m_Entries.Value;
        }

        /***************************************************/

        // The methods whose name, declaring type or description contains every word of the filter, best matches first.
        public static List<MethodDefinition> Definitions(MethodsRequest request)
        {
            string[] words = (request?.Filter ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

            IEnumerable<MethodDefinition> definitions = Entries()
                .Select(e => new { e.Definition, Score = Score(e.Definition, words) })
                .Where(x => x.Score >= 0)
                .OrderByDescending(x => x.Score)
                .Select(x => x.Definition);

            if (request != null && request.MaxCount > 0)
                definitions = definitions.Take(request.MaxCount);

            if (request != null && request.Compact)
                definitions = definitions.Select(Compact);

            return definitions.ToList();
        }

        /***************************************************/

        // Full name of a type, with generic arguments in angle brackets, e.g. System.Collections.Generic.List<BH.oM.Geometry.Point>.
        public static string TypeName(Type type)
        {
            if (type.IsArray)
                return TypeName(type.GetElementType()) + "[" + new string(',', type.GetArrayRank() - 1) + "]";

            if (type.IsGenericParameter)
                return type.Name;

            if (!type.IsGenericType)
                return type.FullName ?? type.Name;

            string name = type.GetGenericTypeDefinition().FullName;
            name = name.Substring(0, name.IndexOf('`'));
            return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(TypeName))}>";
        }

        /***************************************************/

        // Collection types a list input is converted to: arrays, List<T>, HashSet<T> and the interfaces List<T> implements.
        public static bool IsInputCollection(Type type, out Type element)
        {
            element = null;
            if (type == typeof(string))
                return false;

            if (type.IsArray && type.GetArrayRank() == 1)
            {
                element = type.GetElementType();
                return true;
            }

            if (type.IsGenericType && m_InputCollections.Contains(type.GetGenericTypeDefinition()))
            {
                element = type.GetGenericArguments()[0];
                return true;
            }

            return false;
        }

        /***************************************************/
        /**** Public Types                              ****/
        /***************************************************/

        public sealed class Entry
        {
            public MethodInfo Method;
            public MethodDefinition Definition;
        }

        /***************************************************/
        /**** Private Methods - Definitions             ****/
        /***************************************************/

        private static List<Entry> Build()
        {
            return BH.Engine.Base.Query.BHoMMethodList()
                .Where(IsRunnable)
                .Distinct()
                .Select(m => new Entry { Method = m, Definition = Definition(m) })
                .OrderBy(e => e.Definition.DeclaringType, StringComparer.Ordinal)
                .ThenBy(e => e.Definition.Name, StringComparer.Ordinal)
                .ToList();
        }

        /***************************************************/

        // Static, non-generic methods without ref or out parameters: those a client can call with values alone.
        private static bool IsRunnable(MethodInfo method)
        {
            return method != null
                && method.IsPublic
                && method.IsStatic
                && !method.ContainsGenericParameters
                && method.GetParameters().All(p => !p.ParameterType.IsByRef && !p.ParameterType.IsPointer);
        }

        /***************************************************/

        private static MethodDefinition Definition(MethodInfo method)
        {
            MethodDefinition definition = new MethodDefinition
            {
                Name = method.Name,
                DeclaringType = TypeName(method.DeclaringType),
                Assembly = method.DeclaringType.Assembly.GetName().Name,
                Description = NullIfEmpty(method.Description()),
                IsExtensionMethod = method.IsDefined(typeof(ExtensionAttribute), false),
                Inputs = method.GetParameters().Select(Input).ToList(),
                Outputs = Outputs(method)
            };

            definition.IsCallable = definition.Inputs.All(i => i.IsOptional || i.ProtoTypes.Count > 0);
            return definition;
        }

        /***************************************************/

        private static MethodInput Input(ParameterInfo parameter)
        {
            InputAttribute attribute = parameter.Member.GetCustomAttributes<InputAttribute>().FirstOrDefault(a => a.Name == parameter.Name);
            ExchangeType value = ExchangeTypeOf(parameter.ParameterType, true);
            return new MethodInput
            {
                Name = parameter.Name,
                Type = TypeName(parameter.ParameterType),
                Description = NullIfEmpty(parameter.Description(false)),
                IsOptional = parameter.HasDefaultValue || parameter.IsOptional,
                DefaultValue = parameter.HasDefaultValue ? Text(parameter.DefaultValue) : null,
                ProtoTypes = value.ProtoTypes,
                IsList = value.IsList,
                AllowedValues = value.AllowedValues,
                Quantity = Quantity(attribute?.Classification)
            };
        }

        /***************************************************/

        // One output for a single return value, one per item of a returned Output<...>, none for void.
        private static List<MethodOutput> Outputs(MethodInfo method)
        {
            if (method.ReturnType == typeof(void))
                return new List<MethodOutput>();

            if (method.IsMultipleOutputs())
            {
                Type[] types = method.ReturnType.GetGenericArguments();
                Dictionary<int, MultiOutputAttribute> attributes = method.GetCustomAttributes<MultiOutputAttribute>()
                    .GroupBy(a => a.Index).ToDictionary(g => g.Key, g => g.First());

                return types.Select((type, i) =>
                {
                    attributes.TryGetValue(i, out MultiOutputAttribute attribute);
                    return Output(type, attribute?.Name ?? $"Item{i + 1}", attribute?.Description, attribute?.Classification);
                }).ToList();
            }

            OutputAttribute output = method.GetCustomAttribute<OutputAttribute>();
            return new List<MethodOutput> { Output(method.ReturnType, output?.Name ?? "", output?.Description, output?.Classification) };
        }

        /***************************************************/

        private static MethodOutput Output(Type type, string name, string description, ClassificationAttribute classification)
        {
            ExchangeType value = ExchangeTypeOf(type, false);
            return new MethodOutput
            {
                Name = name,
                Type = TypeName(type),
                Description = NullIfEmpty(description),
                ProtoTypes = value.ProtoTypes,
                IsList = value.IsList,
                AllowedValues = value.AllowedValues,
                Quantity = Quantity(classification)
            };
        }

        /***************************************************/

        // A shorter definition for searches: names, types and whether inputs are optional, and the first sentence of the description.
        // The other strings are set to null, so they are left out rather than sent as empty text.
        private static MethodDefinition Compact(MethodDefinition definition)
        {
            return new MethodDefinition
            {
                Name = definition.Name,
                DeclaringType = definition.DeclaringType,
                Assembly = definition.Assembly,
                Description = NullIfEmpty(FirstSentence(definition.Description)),
                IsExtensionMethod = definition.IsExtensionMethod,
                IsCallable = definition.IsCallable,
                Inputs = definition.Inputs.Select(i => new MethodInput { Name = i.Name, Type = i.Type, IsOptional = i.IsOptional, Description = null, DefaultValue = null, Quantity = null }).ToList(),
                Outputs = definition.Outputs.Select(o => new MethodOutput { Name = o.Name, Type = o.Type, Description = null, Quantity = null }).ToList()
            };
        }

        /***************************************************/
        /**** Private Methods - Types                   ****/
        /***************************************************/

        // How values of a C# type are exchanged: whether they are a list, the messages of their items, and the names of an enum.
        // Inputs are lists for the collection types the runner converts to; outputs for any collection, as the runner returns them.
        private static ExchangeType ExchangeTypeOf(Type type, bool isInput)
        {
            bool isList = isInput ? IsInputCollection(type, out Type element) : IsOutputCollection(type, out element);
            Type item = Nullable.GetUnderlyingType(isList ? element : type) ?? (isList ? element : type);

            return new ExchangeType
            {
                IsList = isList,
                ProtoTypes = ProtoTypes(item).ToList(),
                AllowedValues = item.IsEnum ? Enum.GetNames(item).ToList() : new List<string>()
            };
        }

        /***************************************************/

        private static bool IsOutputCollection(Type type, out Type element)
        {
            element = null;
            if (type == typeof(string) || typeof(IDictionary).IsAssignableFrom(type) || !typeof(IEnumerable).IsAssignableFrom(type))
                return false;

            Type enumerable = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>) ? type
                : type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));
            element = enumerable?.GetGenericArguments()[0] ?? typeof(object);
            return true;
        }

        /***************************************************/

        // The messages values of a type are exchanged as. Taken once per type.
        private static List<string> ProtoTypes(Type type)
        {
            return m_ProtoTypes.GetOrAdd(type, t =>
            {
                string wrapper = WrapperName(t);
                if (wrapper != null)
                    return new List<string> { wrapper };

                if (t == typeof(object) || t == typeof(IObject) || t == typeof(IBHoMObject))
                    return new List<string> { oM.Adapters.Protobuf.Constants.AnyMessageName };

                if (IsCollectionOrDictionary(t))
                    return new List<string>();

                // The concrete types with a protobuf message that a value of this type can be.
                List<string> messages = SchemaTypes()
                    .Where(s => t.IsAssignableFrom(s))
                    .Select(s => s.ProtoMessageName())
                    .Where(n => n != "")
                    .Distinct()
                    .OrderBy(n => n, StringComparer.Ordinal)
                    .ToList();

                return messages.Count > MaxListedTypes ? new List<string> { oM.Adapters.Protobuf.Constants.AnyMessageName } : messages;
            });
        }

        /***************************************************/

        // The google.protobuf wrapper single values are exchanged as, as the toolkit writes them and the runner converts them.
        private static string WrapperName(Type type)
        {
            if (type == typeof(double) || type == typeof(decimal)) return "google.protobuf.DoubleValue";
            if (type == typeof(float)) return "google.protobuf.FloatValue";
            if (type == typeof(int) || type == typeof(short) || type == typeof(byte) || type == typeof(sbyte)) return "google.protobuf.Int32Value";
            if (type == typeof(long)) return "google.protobuf.Int64Value";
            if (type == typeof(uint) || type == typeof(ushort)) return "google.protobuf.UInt32Value";
            if (type == typeof(ulong)) return "google.protobuf.UInt64Value";
            if (type == typeof(bool)) return "google.protobuf.BoolValue";
            if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) || type.IsEnum) return "google.protobuf.StringValue";
            if (typeof(IDictionary<string, object>).IsAssignableFrom(type)) return "google.protobuf.Struct";
            return null;
        }

        /***************************************************/

        private static bool IsCollectionOrDictionary(Type type)
        {
            return type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type);
        }

        /***************************************************/

        // The concrete oM types with a message in the installed schemas.
        private static List<Type> SchemaTypes()
        {
            return m_SchemaTypes.Value;
        }

        /***************************************************/
        /**** Private Methods - Text                    ****/
        /***************************************************/

        private static string Quantity(ClassificationAttribute classification)
        {
            return classification is QuantityAttribute quantity ? $"{quantity.GetType().Name} [{quantity.SIUnit}]" : null;
        }

        /***************************************************/

        private static string Text(object value)
        {
            switch (value)
            {
                case null: return "null";
                case bool b: return b ? "true" : "false";
                case double d: return d.ToString("R", CultureInfo.InvariantCulture);
                case float f: return f.ToString("R", CultureInfo.InvariantCulture);
                case IFormattable formattable: return formattable.ToString(null, CultureInfo.InvariantCulture);
                default: return value.ToString();
            }
        }

        /***************************************************/

        // Strings are optional fields: null leaves them out, so clients see them as absent rather than as empty text.
        private static string NullIfEmpty(string text)
        {
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        /***************************************************/

        private static string FirstSentence(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";

            int end = text.IndexOfAny(new[] { '\n', '\r' });
            if (end >= 0)
                text = text.Substring(0, end);

            int stop = text.IndexOf(". ", StringComparison.Ordinal);
            return (stop >= 0 ? text.Substring(0, stop + 1) : text).Trim();
        }

        /***************************************************/

        // -1 if a word is missing, else higher for better matches: a word in the name counts most, then the declaring type, then the description.
        private static int Score(MethodDefinition definition, string[] words)
        {
            int score = 0;
            foreach (string word in words)
            {
                if (definition.Name.Equals(word, StringComparison.OrdinalIgnoreCase))
                    score += 20;
                else if (Contains(definition.Name, word))
                    score += 10;
                else if (Contains(definition.DeclaringType, word))
                    score += 3;
                else if (Contains(definition.Description, word))
                    score += 1;
                else
                    return -1;
            }
            return score;
        }

        /***************************************************/

        private static bool Contains(string text, string word)
        {
            return text != null && text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /***************************************************/
        /**** Private Types                             ****/
        /***************************************************/

        private sealed class ExchangeType
        {
            public bool IsList;
            public List<string> ProtoTypes;
            public List<string> AllowedValues;
        }

        /***************************************************/
        /**** Private Fields                            ****/
        /***************************************************/

        // More implementations than this are listed as google.protobuf.Any: any message is accepted.
        private const int MaxListedTypes = 50;

        private static readonly Lazy<List<Entry>> m_Entries = new Lazy<List<Entry>>(Build);

        private static readonly Lazy<List<Type>> m_SchemaTypes = new Lazy<List<Type>>(() => BH.Engine.Base.Query.BHoMTypeList()
            .Where(t => !t.IsAbstract && !t.IsInterface && !t.ContainsGenericParameters && t.IsInSchema())
            .ToList());

        private static readonly ConcurrentDictionary<Type, List<string>> m_ProtoTypes = new ConcurrentDictionary<Type, List<string>>();

        private static readonly HashSet<Type> m_InputCollections = new HashSet<Type>
        {
            typeof(List<>), typeof(IEnumerable<>), typeof(IList<>), typeof(ICollection<>),
            typeof(IReadOnlyList<>), typeof(IReadOnlyCollection<>), typeof(HashSet<>)
        };

        /***************************************************/
    }
}
