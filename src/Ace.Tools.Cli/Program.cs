using Ace.Tools.Cli;

if (args is not ["backup" or "nextcloud", ..])
    return await ToolApp.RunAsync(args, Console.Out, Console.Error, CancellationToken.None);

using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancel = (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancel;
try
{
    return await ToolApp.RunAsync(args, Console.Out, Console.Error, cancellation.Token);
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    Console.Error.WriteLine("Canceled.");
    return 130;
}
finally
{
    Console.CancelKeyPress -= cancel;
}
