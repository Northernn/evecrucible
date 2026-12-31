using EveCrucible.Server;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var server = new MainServer();

await server.RunAsync(configPath: null, ct: cts.Token);
