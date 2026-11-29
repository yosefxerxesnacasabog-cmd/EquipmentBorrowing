using System.Diagnostics;
using System.Text.Json;
using Xunit.Abstractions;

namespace EquipmentBorrowing.IntegrationTests.Fixtures;

// Launches the real API DLL on a dynamic loopback port. No replacement routes,
// clock switch or reset hook is added to the production host.
internal sealed class ApiProcess : IAsyncDisposable
{
    private readonly Process process;
    private readonly ITestOutputHelper output;
    public HttpClient Client { get; }
    public int Id => process.Id;

    private ApiProcess(Process process, Uri address, ITestOutputHelper output)
    {
        this.process = process;
        this.output = output;
        Client = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(15) };
    }

    public static async Task<ApiProcess> StartAsync(string connectionString, ITestOutputHelper output)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "EquipmentBorrowing.slnx")))
            directory = directory.Parent;
        if (directory is null) throw new InvalidOperationException("Run restart tests from a built repository checkout.");
        var apiRoot = Path.Combine(directory.FullName, "src", "EquipmentBorrowing.Api");
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var dll = Path.Combine(apiRoot, "bin", configuration, "net10.0", "EquipmentBorrowing.Api.dll");
        if (!File.Exists(dll)) throw new InvalidOperationException("Build the API before the real-process restart test.");
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = apiRoot, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add(dll);
        start.ArgumentList.Add("--urls");
        start.ArgumentList.Add("http://127.0.0.1:0");
        start.Environment["EQUIPMENT_BORROWING_CONNECTION"] = connectionString;
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        var listening = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, args) =>
        {
            const string marker = "Now listening on: ";
            var index = args.Data?.IndexOf(marker, StringComparison.Ordinal) ?? -1;
            if (index >= 0 && Uri.TryCreate(args.Data![(index + marker.Length)..].Trim(), UriKind.Absolute, out var uri))
                listening.TrySetResult(uri);
        };
        // Drain diagnostics to prevent child pipe blockage; never publish raw logs
        // containing workstation paths or connection settings.
        process.ErrorDataReceived += (_, _) => { };
        process.Exited += (_, _) => listening.TrySetException(new InvalidOperationException("API process exited before readiness."));
        var started = false;
        try
        {
            if (!process.Start()) throw new InvalidOperationException("Could not start API process.");
            started = true;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            var address = await listening.Task.WaitAsync(TimeSpan.FromSeconds(30));
            output.WriteLine("PROCESS " + JsonSerializer.Serialize(new { action = "started real API DLL", pid = process.Id, address = address.ToString() }));
            return new ApiProcess(process, address, output);
        }
        catch
        {
            if (started && !process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); }
            process.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        var pid = process.Id;
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        }
        Assert.True(process.HasExited);
        output.WriteLine("PROCESS " + JsonSerializer.Serialize(new { action = "stopped real API process", pid, exited = process.HasExited }));
        process.Dispose();
    }
}
