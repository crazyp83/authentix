using Authentix.Cli;
using Authentix.Core;

return await new CliApp(Console.Out, Console.Error, dataDir => new AuthentixServices(dataDir)).RunAsync(args);
