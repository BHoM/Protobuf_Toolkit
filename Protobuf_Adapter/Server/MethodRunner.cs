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
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using BH.Engine.Adapters.Protobuf;
using BH.Engine.Reflection;
using BH.oM.Adapters.Protobuf.Methods;
using BH.oM.Base;
using BH.oM.Base.Debugging;

namespace BH.Adapter.Protobuf
{
    // Runs a method of the catalogue: picks the method, converts the inputs to its parameter types, runs it and packs its outputs.
    internal static class MethodRunner
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        // Runs can happen at the same time. The BHoM event log is one list for the whole process, so instead of reading it, the
        // events recorded during a run are collected as they are raised, into the list of the run that raised them.
        public static RunMethodResponse Run(RunMethodRequest request)
        {
            List<Event> events = new List<Event>();
            m_RunEvents.Value = events;

            RunMethodResponse response = new RunMethodResponse();
            try
            {
                Run(request, response);
            }
            catch (Exception e)
            {
                response.Success = false;
                BH.Engine.Base.Compute.RecordError($"The method server failed to run the method: {e.Message}");
            }
            finally
            {
                m_RunEvents.Value = null;
            }

            lock (events)
            {
                foreach (Event e in events)
                {
                    if (e.Type == EventType.Error)
                        response.Errors.Add(e.Message);
                    else if (e.Type == EventType.Warning)
                        response.Warnings.Add(e.Message);
                }
            }

            return response;
        }

        /***************************************************/
        /**** Private Methods                           ****/
        /***************************************************/

        // Adds an event recorded anywhere in the process to the run it was recorded in, if any. The run is found through an
        // AsyncLocal, which also flows into tasks and parallel loops the method starts. Events recorded while BHoM is told to
        // suppress them are not raised, so they are not collected either.
        private static void OnEventRecorded(object sender, Event e)
        {
            List<Event> events = m_RunEvents.Value;
            if (events == null || e == null)
                return;

            lock (events)
                events.Add(e);
        }

        /***************************************************/

        private static void Run(RunMethodRequest request, RunMethodResponse response)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Name))
            {
                BH.Engine.Base.Compute.RecordError("No method name given.");
                return;
            }

            List<MethodValue> inputs = request.Inputs ?? new List<MethodValue>();
            List<MethodCatalogue.Entry> candidates = Candidates(request);
            if (candidates.Count == 0)
            {
                BH.Engine.Base.Compute.RecordError($"No method {Describe(request)} found.");
                return;
            }

            // Of the candidates the inputs fit, the one whose parameter types are closest to the types of the inputs.
            MethodInfo method = null;
            object[] arguments = null;
            int best = int.MaxValue;
            foreach (MethodCatalogue.Entry candidate in candidates)
            {
                if (TryBind(candidate.Method, inputs, out object[] args, out int distance) && distance < best)
                {
                    method = candidate.Method;
                    arguments = args;
                    best = distance;
                }
            }

            if (method == null)
            {
                BH.Engine.Base.Compute.RecordError($"The inputs do not fit the {candidates.Count} method(s) {Describe(request)}. " +
                    $"Inputs given: {string.Join(", ", inputs.Select(Describe))}.");
                return;
            }

            object result;
            try
            {
                result = method.Invoke(null, arguments);
            }
            catch (TargetInvocationException e)
            {
                BH.Engine.Base.Compute.RecordError($"{method.DeclaringType.FullName}.{method.Name} threw an exception: {e.InnerException?.Message ?? e.Message}");
                return;
            }

            response.Outputs = Outputs(method, result);
            response.Success = true;
        }

        /***************************************************/

        // Methods of the given name: of the given declaring type, or else extension methods. Narrowed to the input types if given.
        private static List<MethodCatalogue.Entry> Candidates(RunMethodRequest request)
        {
            IEnumerable<MethodCatalogue.Entry> candidates = MethodCatalogue.Entries().Where(e => e.Definition.Name == request.Name);

            if (!string.IsNullOrWhiteSpace(request.DeclaringType))
                candidates = candidates.Where(e => e.Definition.DeclaringType == request.DeclaringType);
            else
                candidates = candidates.Where(e => e.Definition.IsExtensionMethod);

            if (request.InputTypes != null && request.InputTypes.Count > 0)
                candidates = candidates.Where(e => e.Definition.Inputs.Select(i => i.Type).SequenceEqual(request.InputTypes));

            return candidates.ToList();
        }

        /***************************************************/

        // The arguments of a call with the given inputs, with default values for the optional parameters left out.
        // The distance adds up how far each input is from its parameter type: 0 for the exact type.
        private static bool TryBind(MethodInfo method, List<MethodValue> inputs, out object[] arguments, out int distance)
        {
            ParameterInfo[] parameters = method.GetParameters();
            arguments = new object[parameters.Length];
            distance = 0;
            if (inputs.Count > parameters.Length)
                return false;

            for (int i = 0; i < parameters.Length; i++)
            {
                if (i < inputs.Count)
                {
                    if (!TryConvert(inputs[i], parameters[i].ParameterType, out arguments[i], out int d))
                        return false;
                    distance += d;
                }
                else if (parameters[i].HasDefaultValue)
                    arguments[i] = parameters[i].DefaultValue;
                else if (parameters[i].IsOptional)
                    arguments[i] = Type.Missing;
                else
                    return false;
            }

            return true;
        }

        /***************************************************/

        private static bool TryConvert(MethodValue value, Type type, out object result, out int distance)
        {
            List<object> items = value?.Items ?? new List<object>();
            bool isList = value?.IsList ?? false;

            if (MethodCatalogue.IsInputCollection(type, out Type element))
            {
                // A list of single values may also come as one google.protobuf.ListValue.
                if (!isList && items.Count == 1 && items[0] is IList inner)
                    items = inner.Cast<object>().ToList();
                else if (!isList && items.Count == 1)
                    return Fail(out result, out distance);

                return TryConvertCollection(items, type, element, out result, out distance);
            }

            if (isList)
            {
                // A collection given to a parameter that is not one, e.g. object: passed as a list.
                result = items;
                distance = Distance(typeof(List<object>), type);
                return type.IsAssignableFrom(typeof(List<object>)) || Fail(out result, out distance);
            }

            if (items.Count > 1)
                return Fail(out result, out distance);

            return TryConvertItem(items.Count == 0 ? null : items[0], type, out result, out distance);
        }

        /***************************************************/

        private static bool TryConvertCollection(List<object> items, Type type, Type element, out object result, out int distance)
        {
            distance = 0;
            List<object> converted = new List<object>();
            foreach (object item in items)
            {
                if (!TryConvertItem(item, element, out object c, out int d))
                    return Fail(out result, out distance);
                converted.Add(c);
                distance = Math.Max(distance, d);
            }

            if (type.IsArray)
            {
                Array array = Array.CreateInstance(element, converted.Count);
                for (int i = 0; i < converted.Count; i++)
                    array.SetValue(converted[i], i);
                result = array;
                return true;
            }

            Type concrete = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(HashSet<>)
                ? typeof(HashSet<>).MakeGenericType(element)
                : typeof(List<>).MakeGenericType(element);
            result = Activator.CreateInstance(concrete);
            MethodInfo add = concrete.GetMethod("Add");
            foreach (object c in converted)
                add.Invoke(result, new[] { c });

            return true;
        }

        /***************************************************/

        private static bool TryConvertItem(object item, Type type, out object result, out int distance)
        {
            result = null;
            distance = 0;
            Type target = Nullable.GetUnderlyingType(type) ?? type;

            if (item == null)
                return !type.IsValueType || target != type;

            Type itemType = item.GetType();
            if (target.IsAssignableFrom(itemType))
            {
                result = item;
                distance = Distance(itemType, target);
                return true;
            }

            // Nested collections, e.g. List<List<double>>, come as google.protobuf.ListValue.
            if (item is IList list && MethodCatalogue.IsInputCollection(target, out Type element))
                return TryConvertCollection(list.Cast<object>().ToList(), target, element, out result, out distance);

            distance = 1;
            if (target.IsEnum)
            {
                if (item is string name && Enum.GetNames(target).Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    result = Enum.Parse(target, name, true);
                    return true;
                }
                if (IsInteger(itemType))
                {
                    result = Enum.ToObject(target, item);
                    return true;
                }
                return false;
            }

            if (target == typeof(Guid) && item is string text && Guid.TryParse(text, out Guid guid))
            {
                result = guid;
                return true;
            }

            // Numbers of another type, e.g. a double for an int parameter, as long as the value is kept exactly.
            if (IsNumber(target) && IsNumber(itemType))
            {
                try
                {
                    object number = System.Convert.ChangeType(item, target, CultureInfo.InvariantCulture);
                    if (System.Convert.ToDouble(number, CultureInfo.InvariantCulture) == System.Convert.ToDouble(item, CultureInfo.InvariantCulture))
                    {
                        result = number;
                        return true;
                    }
                }
                catch (Exception)
                {
                }
            }

            return false;
        }

        /***************************************************/

        // One output for a single return value, one per item of a returned Output<...>, none for void.
        private static List<MethodValue> Outputs(MethodInfo method, object result)
        {
            if (method.ReturnType == typeof(void))
                return new List<MethodValue>();

            if (method.IsMultipleOutputs() && result is IOutput output)
            {
                return output.GetType().GetProperties()
                    .Where(p => p.Name.StartsWith("Item") && int.TryParse(p.Name.Substring(4), out _))
                    .OrderBy(p => int.Parse(p.Name.Substring(4)))
                    .Select(p => ToValue(p.GetValue(output)))
                    .ToList();
            }

            return new List<MethodValue> { ToValue(result) };
        }

        /***************************************************/

        private static MethodValue ToValue(object value)
        {
            if (value == null)
                return new MethodValue();

            if (value is string || value is IDictionary || !(value is IEnumerable collection))
            {
                value = Normalise(value);
                return new MethodValue { Items = Writable(value) ? new List<object> { value } : new List<object>() };
            }

            return new MethodValue { IsList = true, Items = collection.Cast<object>().Select(Normalise).Where(Writable).ToList() };
        }

        /***************************************************/

        // Single values the toolkit has no wrapper for, turned into the wrapper the method definitions announce for them.
        private static object Normalise(object value)
        {
            switch (value)
            {
                case short s: return (int)s;
                case byte b: return (int)b;
                case sbyte s: return (int)s;
                case ushort u: return (uint)u;
                case decimal d: return (double)d;
                case char c: return c.ToString();
                default: return value;
            }
        }

        /***************************************************/

        // Values that can be written as google.protobuf.Any: BHoM objects with a protobuf message, single values, and collections of them.
        private static bool Writable(object value)
        {
            if (value == null || value is string || value is Guid || value is Enum || value is IDictionary || value is IEnumerable)
                return true;

            if (value is double || value is float || value is int || value is long || value is uint || value is ulong || value is bool)
                return true;

            Type type = value.GetType();
            if (value is IObject && type.IsInSchema())
                return true;

            BH.Engine.Base.Compute.RecordWarning($"An output of type {type.FullName} has no protobuf definition in the installed schemas and has been left out.");
            return false;
        }

        /***************************************************/

        // How far a type is from a parameter type: 0 for the same type, 1 per base class, more for an interface or object.
        private static int Distance(Type type, Type target)
        {
            if (type == target)
                return 0;
            if (target == typeof(object))
                return 100;
            if (target.IsInterface)
                return 10;

            int distance = 0;
            for (Type t = type; t != null && t != target; t = t.BaseType)
                distance++;
            return distance;
        }

        /***************************************************/

        private static bool IsInteger(Type type)
        {
            return type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte)
                || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort) || type == typeof(sbyte);
        }

        /***************************************************/

        private static bool IsNumber(Type type)
        {
            return IsInteger(type) || type == typeof(double) || type == typeof(float) || type == typeof(decimal);
        }

        /***************************************************/

        private static bool Fail(out object result, out int distance)
        {
            result = null;
            distance = int.MaxValue;
            return false;
        }

        /***************************************************/

        private static string Describe(RunMethodRequest request)
        {
            string owner = string.IsNullOrWhiteSpace(request.DeclaringType) ? "(extension method)" : request.DeclaringType;
            string types = request.InputTypes != null && request.InputTypes.Count > 0 ? $"({string.Join(", ", request.InputTypes)})" : "";
            return $"{owner}.{request.Name}{types}";
        }

        /***************************************************/

        private static string Describe(MethodValue value)
        {
            if (value == null || value.Items == null || value.Items.Count == 0)
                return "null";

            string types = string.Join(" | ", value.Items.Select(i => i?.GetType().Name ?? "null").Distinct());
            return value.IsList ? $"list of {types}" : types;
        }

        /***************************************************/
        /**** Private Fields                            ****/
        /***************************************************/

        // The events of the run on the current thread or task, null outside of a run.
        private static readonly AsyncLocal<List<Event>> m_RunEvents = new AsyncLocal<List<Event>>();

        /***************************************************/
        /**** Static Constructor                        ****/
        /***************************************************/

        static MethodRunner()
        {
            BH.Engine.Base.Compute.EventRecorded += OnEventRecorded;
        }

        /***************************************************/
    }
}
