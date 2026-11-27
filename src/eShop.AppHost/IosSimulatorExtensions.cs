using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Aspire.Hosting.Maui;
using Microsoft.Extensions.DependencyInjection;

namespace eShop.AppHost;

internal static class IosSimulatorExtensions
{
    private const string ChooseSimulatorCommand = "choose-simulator";
    private const string SimulatorInput = "simulator";

    /// <summary>
    /// Adds a "Choose simulator" dashboard command that picks the iOS Simulator the app runs on.
    /// </summary>
    /// <remarks>
    /// Without a choice, the app runs on <paramref name="defaultSimulatorId"/>, or else on the booted simulator.
    /// IDs of simulators that no longer exist are ignored. Left to itself, the iOS SDK can pick a simulator that no
    /// longer exists.
    /// </remarks>
    public static IResourceBuilder<MauiiOSSimulatorResource> WithSimulatorPicker(
        this IResourceBuilder<MauiiOSSimulatorResource> builder, string? defaultSimulatorId)
    {
        string? selectedSimulatorId = null;

        builder.WithArgs(async context =>
        {
            var simulators = await GetSimulatorsAsync(context.CancellationToken);
            var simulatorId = ResolveSimulatorId(simulators, selectedSimulatorId, defaultSimulatorId);
            if (!string.IsNullOrWhiteSpace(simulatorId))
            {
                context.Args.Add($"-p:_DeviceName=:v2:udid={simulatorId}");
            }
        });

        return builder.WithCommand(ChooseSimulatorCommand, "Choose simulator", async context =>
        {
            var simulatorId = context.Arguments[SimulatorInput].Value;
            if (string.IsNullOrWhiteSpace(simulatorId))
            {
                return CommandResults.Failure("No simulator was chosen.");
            }

            selectedSimulatorId = simulatorId;

            var notifications = context.Services.GetRequiredService<ResourceNotificationService>();
            var isRunning = notifications.TryGetCurrentState(context.ResourceName, out var resourceEvent)
                && resourceEvent.Snapshot.State?.Text == KnownResourceStates.Running;

            var commands = context.Services.GetRequiredService<ResourceCommandService>();
            return await commands.ExecuteCommandAsync(builder.Resource,
                isRunning ? KnownResourceCommands.RestartCommand : KnownResourceCommands.StartCommand,
                context.CancellationToken);
        },
        new CommandOptions
        {
            Description = "Pick the iOS Simulator to run the app on, then start the app on it.",
            IconName = "PhoneLaptop",
            Arguments =
            [
                new InteractionInput
                {
                    Name = SimulatorInput,
                    Label = "Simulator",
                    InputType = InputType.Choice,
                    Required = true,
                    AllowCustomChoice = true,
                    DynamicLoading = new InputLoadOptions
                    {
                        AlwaysLoadOnStart = true,
                        LoadCallback = async context =>
                        {
                            var simulators = await GetSimulatorsAsync(context.CancellationToken);
                            context.Input.Options = [.. simulators.Select(s => KeyValuePair.Create(s.Udid, s.DisplayName))];
                            context.Input.Value = ResolveSimulatorId(simulators, selectedSimulatorId, defaultSimulatorId);
                        }
                    }
                }
            ]
        });
    }

    /// <summary>
    /// Picks the first candidate that is an available simulator, or else the booted simulator, or else an iPhone.
    /// </summary>
    private static string? ResolveSimulatorId(IReadOnlyList<Simulator> simulators, params string?[] candidates)
    {
        var requested = candidates.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();

        // Without the simulator list (for example, the MAUI CLI isn't installed), trust the requested ID.
        if (simulators.Count == 0)
        {
            return requested.FirstOrDefault();
        }

        return requested.FirstOrDefault(c => simulators.Any(s => string.Equals(s.Udid, c, StringComparison.OrdinalIgnoreCase)))
            ?? simulators.FirstOrDefault(s => s.IsBooted)?.Udid
            ?? simulators.FirstOrDefault(s => s.Name.StartsWith("iPhone", StringComparison.Ordinal))?.Udid;
    }

    private sealed record Simulator(string Udid, string Name, string Runtime, bool IsBooted)
    {
        public string DisplayName => IsBooted ? $"{Name} ({Runtime}) - Booted" : $"{Name} ({Runtime})";
    }

    /// <summary>
    /// Lists the available iOS simulators, booted ones first, using the MAUI CLI (the "maui" .NET tool).
    /// </summary>
    private static async Task<IReadOnlyList<Simulator>> GetSimulatorsAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return [];
        }

        string output;
        try
        {
            using var process = Process.Start(new ProcessStartInfo("maui", "device list --platform ios --json")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });
            if (process is null)
            {
                return [];
            }

            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            await stderr;
            await process.WaitForExitAsync(cancellationToken);
            if (process.ExitCode != 0)
            {
                return [];
            }
        }
        catch (Win32Exception)
        {
            // The MAUI CLI isn't installed: dotnet tool install -g Microsoft.Maui.Cli
            return [];
        }

        using var json = JsonDocument.Parse(output);
        return [.. json.RootElement.EnumerateArray()
            .Where(d => d.GetProperty("type").GetString() == "Simulator")
            .Select(d => new Simulator(
                d.GetProperty("identifier").GetString()!,
                d.GetProperty("name").GetString()!,
                d.GetProperty("version_name").GetString()!,
                d.GetProperty("state").GetString() == "Booted"))
            .OrderByDescending(s => s.IsBooted)];
    }
}
