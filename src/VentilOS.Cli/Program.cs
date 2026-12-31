using VentilOS.Cli;
using VentilOS.Core.Ipc;

using var client = new FeedClient();
return await Commands.RunAsync(args, client, Console.Out, Console.Error);
