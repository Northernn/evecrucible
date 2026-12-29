using System.Net;
using EveCrucible.Network;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var server = new MachoTcpServer(IPAddress.Any, 26000);
await server.RunAsync(cts.Token);

