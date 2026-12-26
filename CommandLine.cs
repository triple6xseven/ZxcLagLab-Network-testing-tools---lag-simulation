using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

static class CommandLine
{
    public static int Run(string[] args) { try { return RunAsync(args).GetAwaiter().GetResult(); } catch (InvalidOperationException e) { Console.Error.WriteLine(e.ToString()); return 1; } catch (DllNotFoundException e) { Console.Error.WriteLine(e.ToString()); return 1; } catch (Exception e) { Console.Error.WriteLine(e.ToString()); return 2; } }
    static async Task<int> RunAsync(string[] args)
    {
        if (args.Contains("--monitor-test")) return await MonitoringTests.Run();
        if (args.Length == 2 && args[0] == "--monitor-ui-checks") return MonitoringUiChecks.Run(args[1]);
        if (args.Length == 2 && args[0] == "--workflow-checks") return VisualChecks.RunWorkflows(args[1]);
        if(args.Contains("--studio-test"))return await StudioTests.Run();
        if(args.Contains("--studio-soak"))return await StudioTests.Soak();
        if(args.Contains("--studio-native-check"))return await StudioTests.NativeCapture();
        if (args.Length == 1 && args[0] == "--studio-native-effects") return await NativeEffectsCheck.Run();
        if(args.Length==2&&args[0]=="--studio-render-checks")return VisualChecks.RunStudio(args[1]);
        if(args.Contains("--connections")){foreach(var row in ConnectionInventory.Read())Console.WriteLine($"{row.Protocol} {row.Local} -> {row.Remote} PID={row.Pid} {row.Process} {row.State} [{row.Attribution}]");return 0;}
        if (args.Contains("--driver-check")) return DriverChecks.Run(args.Contains("--open"));
        if(args.Length==2&&args[0]=="--render-checks")return VisualChecks.Run(args[1]);
        if (args.Contains("--self-test")) return SelfTests.Run();
        if (args.Contains("--help") || args.Contains("-h")) { Console.WriteLine("zxc LagLab " + Engine.Version + "\n--studio-test | --studio-soak | --connections\n--validate FILE\n--examples FOLDER\n--run FILE | --batch FOLDER\n  --process NAME | --ip ADDRESS [--port N] | --all\n  --target FILE | --report FILE [--duration SECONDS] [--probe HOST] [--feedback]\nExit: 0 success; 1 run failure; 2 validation/usage; 130 interrupted.\nRun requires administrator rights; validate/self-test do not load WinDivert."); return 0; }
        string Value(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[i + 1] : null; }
        if (Value("--examples") is string folder) { Directory.CreateDirectory(folder); foreach (var s in new[] { ScenarioLibrary.Example("wifi", 60, 40, 3), ScenarioLibrary.Example("mobile", 120, 80, 2, 128), ScenarioLibrary.Example("bufferbloat", 40, 20, 0, 32) }) File.WriteAllText(Path.Combine(folder, s.Name + ".zxcscenario"), JsonSerializer.Serialize(s, ModelJson.Options)); return 0; }
        Scenario Read(string file) { if (new FileInfo(file).Length > 64 * 1024 * 1024) throw new ArgumentException("Scenario exceeds 64 MiB"); var s = JsonSerializer.Deserialize<Scenario>(File.ReadAllText(file), ModelJson.Options) ?? throw new ArgumentException("Empty scenario"); s.Validate(); return s; }
        if (Value("--validate") is string validate) { var s = Read(validate); Console.WriteLine($"Valid: {s.Name}; clips={s.Clips.Count}; duration={s.Length:0.###}s; loops={s.Loops}"); return 0; }
        var files = Value("--run") is string single ? new[] { single } : Value("--batch") is string batch ? Directory.GetFiles(batch, "*.zxcscenario") : throw new ArgumentException("Use --help");
        if (files.Length == 0) throw new ArgumentException("No scenarios found");
        RunTarget target = Value("--target") is string tf ? JsonSerializer.Deserialize<RunTarget>(File.ReadAllText(tf), ModelJson.Options) : null;
        if (target == null && Value("--process") == null && Value("--ip") == null && !args.Contains("--all")) throw new ArgumentException("Explicit target required: --process, --ip, --all or --target FILE");
        double duration = 0; if (Value("--duration") is string d && (!double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out duration) || !double.IsFinite(duration) || duration <= 0)) throw new ArgumentException("Invalid --duration");
        var plans = files.Select(Read).ToArray(); if (plans.Any(p => p.Loops == 0) && duration == 0) throw new ArgumentException("Infinite scenarios require --duration in CLI");
        using var cancel = new CancellationTokenSource(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); }; int result = 0;
        for (int i = 0; i < plans.Length; i++)
        {
            var settings = target?.ToSettings() ?? new Settings { Tcp = true, Udp = true, Proc = Value("--process") ?? "", Ip = Value("--ip") ?? "", Port = Value("--port") ?? "", All = args.Contains("--all"), ProbeFeedback = args.Contains("--feedback"),Loop=args.Contains("--loopback") };
            settings.Seed(); var engine = new Engine(settings); engine.SetTrafficRules(settings.TrafficRules??new()); engine.AllowDriverLoad=args.Contains("--allow-driver-load"); using var run = new ScenarioRunner(engine, settings) { ProbeHost = Value("--probe") ?? target?.Probe ?? "1.1.1.1" };
            try
            {
                await run.StartAsync(plans[i]);
                while (run.Running && !cancel.IsCancellationRequested && (duration == 0 || run.Position < duration)) await Task.Delay(50);
                await run.StopAsync(cancel.IsCancellationRequested); await engine.StopAsync(); run.CaptureFinalStats();
                string path = Value("--report") ?? "laglab-report.json"; if (files.Length > 1) path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetFileNameWithoutExtension(path) + "-" + i + ".json"); run.Export(path);
                Console.WriteLine(plans[i].Name + ": " + run.Report.Result + " -> " + Path.GetFullPath(path));
                if (run.Report.Error.Length > 0 || engine.SendErrors > 0 || run.Report.Result is "failed" or "transport-stopped") result = 1;
            }
            finally { await engine.StopAsync(); }
            if (cancel.IsCancellationRequested) return 130;
        }
        return result;
    }
}
