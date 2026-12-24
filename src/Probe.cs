namespace Helpdesk;

enum CheckKind { Storage, Devices, Network, Dumps }

record Probe(CheckKind Kind, DateTime CheckedUtc, string Metrics, string LocalDetails)
{
    // Only accept one exact marker on the last line. No generated arguments.
    public static CheckKind? Suggestion(string text) =>
        text.TrimEnd().Split('\n').Last().Trim() switch {
            "[CHECK:STORAGE]" => CheckKind.Storage,
            "[CHECK:DEVICES]" => CheckKind.Devices,
            "[CHECK:NETWORK]" => CheckKind.Network,
            "[CHECK:DUMPS]" => CheckKind.Dumps,
            _ => null
        };

    public static string StorageStatus(int? code) => code switch {
        0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown"
    };
}
