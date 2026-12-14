using FfxivImeBridge.Fcitx.Diagnostics;

var settings = new ProbeSettings { Address = args.Length > 0 ? args[0] : null, UnixUserId = args.Length > 1 ? uint.Parse(args[1]) : null };

Console.OutputEncoding = System.Text.Encoding.UTF8;
var report = await TransportProbe.RunAsync(settings, step => Console.WriteLine(step));
Console.WriteLine(report.Summary);
return report.Succeeded ? 0 : 1;
