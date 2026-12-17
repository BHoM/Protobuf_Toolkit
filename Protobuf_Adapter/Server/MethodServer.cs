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
using System.Threading.Tasks;
using BH.Engine.Adapters.Protobuf;
using BH.oM.Adapters.Protobuf.Methods;
using BH.oM.Base;
using Grpc.Core;

namespace BH.Adapter.Protobuf
{
    [Description("A gRPC server that lists and runs the BHoM methods loaded in this process, for clients in other runtimes such as Rust or C++. \n" +
        "It serves the bhom.adapters.protobuf.methods.MethodService of Protos/services/method_service.proto, over HTTP/2 without TLS. \n" +
        "Messages are written and read with the installed protobuf schemas, so BHoM objects passed as inputs or outputs must have a protobuf definition.")]
    public class MethodServer : IDisposable
    {
        /***************************************************/
        /**** Properties                                ****/
        /***************************************************/

        [Description("Full name of the gRPC service, as in method_service.proto.")]
        public const string ServiceName = "bhom.adapters.protobuf.methods.MethodService";

        [Description("Port used when none is given.")]
        public const int DefaultPort = 50051;

        [Description("Host name or address the server listens on.")]
        public string Host { get; }

        [Description("Port the server listens on. If 0 was asked for, the port the system picked once started.")]
        public int Port { get; private set; }

        [Description("True while the server is listening.")]
        public bool IsRunning => m_Server != null;

        /***************************************************/
        /**** Constructors                              ****/
        /***************************************************/

        [Description("Creates a method server. Call Start to start listening.")]
        public MethodServer(int port = DefaultPort, string host = "localhost")
        {
            Port = port;
            Host = string.IsNullOrWhiteSpace(host) ? "localhost" : host;
        }

        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        [Description("Loads the BHoM assemblies, builds the list of methods and starts listening.")]
        public void Start()
        {
            if (m_Server != null)
                return;

            BH.Engine.Base.Compute.LoadAllAssemblies();
            MethodCatalogue.Entries();

            ServerServiceDefinition service = ServerServiceDefinition.CreateBuilder()
                .AddMethod(Method<MethodsRequest, MethodsResponse>("GetMethods"), (request, context) => Task.Run(() => GetMethods(request)))
                .AddMethod(Method<RunMethodRequest, RunMethodResponse>("RunMethod"), (request, context) => Task.Run(() => RunMethod(request)))
                .Build();

            Server server = new Server
            {
                Services = { service },
                Ports = { new ServerPort(Host, Port, ServerCredentials.Insecure) }
            };
            server.Start();

            Port = server.Ports.First().BoundPort;
            m_Server = server;
        }

        /***************************************************/

        [Description("Stops listening, after the calls in progress have finished.")]
        public void Stop()
        {
            Server server = m_Server;
            m_Server = null;
            server?.ShutdownAsync().Wait();
        }

        /***************************************************/

        public void Dispose()
        {
            Stop();
        }

        /***************************************************/

        [Description("Answers a MethodsRequest: the methods this process can run, as the GetMethods call of the service does.")]
        public static MethodsResponse GetMethods(MethodsRequest request)
        {
            return new MethodsResponse { Methods = MethodCatalogue.Definitions(request) };
        }

        /***************************************************/

        [Description("Answers a RunMethodRequest: runs the method and returns its outputs, as the RunMethod call of the service does.")]
        public static RunMethodResponse RunMethod(RunMethodRequest request)
        {
            return MethodRunner.Run(request);
        }

        /***************************************************/
        /**** Private Methods                           ****/
        /***************************************************/

        // A unary call whose messages are written and read by the toolkit, with the installed schemas.
        private static Method<TRequest, TResponse> Method<TRequest, TResponse>(string name)
            where TRequest : class, IObject
            where TResponse : class, IObject
        {
            return new Method<TRequest, TResponse>(MethodType.Unary, ServiceName, name, Marshaller<TRequest>(), Marshaller<TResponse>());
        }

        /***************************************************/

        private static Marshaller<T> Marshaller<T>() where T : class, IObject
        {
            return Marshallers.Create<T>(
                value => value.ToProtobuf(),
                bytes => bytes.FromProtobuf(typeof(T)) as T ?? throw new InvalidOperationException($"The message could not be read as {typeof(T).Name}."));
        }

        /***************************************************/
        /**** Private Fields                            ****/
        /***************************************************/

        private volatile Server m_Server;

        /***************************************************/
    }
}
