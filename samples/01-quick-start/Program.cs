using Beesum.Samples.QuickStart;

var vttPath = args.Length > 0 ? args[0] : "samples/demo/smoke.vtt";
return await QuickStartSample.RunAsync(vttPath, Console.Out, Console.Error);
