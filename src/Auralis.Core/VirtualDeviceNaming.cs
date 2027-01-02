using System.Globalization;

namespace Auralis.Core;

public enum VirtualDeviceRole
{
    Input,
    Bus
}

/// <summary>Names are presentation only; endpoint IDs and routing IDs remain unchanged.</summary>
public static class VirtualDeviceNaming
{
    public static string GetInputName(int index) => GetName(VirtualDeviceRole.Input, index);
    public static string GetBusName(int index) => GetName(VirtualDeviceRole.Bus, index);

    public static string GetName(VirtualDeviceRole role, int index)
    {
        if (index is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(index));
        return role switch
        {
            VirtualDeviceRole.Input => $"Auralis Input {index}",
            VirtualDeviceRole.Bus => $"Auralis Output {index}",
            _ => throw new ArgumentOutOfRangeException(nameof(role))
        };
    }

    /// <summary>Accepts an exact adapter name or its final Windows endpoint-name parentheses.</summary>
    public static bool TryParse(string? name, out VirtualDeviceRole role, out int index)
    {
        role = default; index = 0;
        if (string.IsNullOrWhiteSpace(name)) return false;
        var candidate = name.Trim();
        if (TryParseAdapterName(candidate, out role, out index)) return true;
        // Windows combines the bridge pin name with the adapter name, for example
        // “录音 (虚拟输入 1)”. Older packages used “SinkDescription Sample”.
        char opening;
        if (candidate.EndsWith(')')) opening = '(';
        else if (candidate.EndsWith('）')) opening = '（';
        else return false;
        int start = candidate.LastIndexOf(opening);
        if (start <= 0) return false;
        return TryParseAdapterName(candidate[(start + 1)..^1].Trim(), out role, out index);
    }

    public static string GetDisplayName(string name) =>
        TryParse(name, out var role, out int index) ? GetName(role, index) : name;

    /// <summary>Known virtual names match both naming generations by role and complete index.</summary>
    public static bool MatchesExpectedName(string actualName, string? expectedName)
    {
        if (string.IsNullOrWhiteSpace(expectedName)) return false;
        if (TryParse(expectedName, out var expectedRole, out int expectedIndex))
            return TryParse(actualName, out var actualRole, out int actualIndex) &&
                actualRole == expectedRole && actualIndex == expectedIndex;
        // Preserve name-substring selection for users' existing physical-device profiles.
        return actualName.Contains(expectedName, StringComparison.OrdinalIgnoreCase);
    }

    public static bool MatchesExpectedName(AudioDeviceInfo actualDevice, string? expectedName) =>
        MatchesExpectedName(TryParse(expectedName, out _, out _) ? actualDevice.IdentityName : actualDevice.Name, expectedName);

    // Enumeration can retain old display-name recognition if Windows has not published the interface property.
    // A present, unrelated interface cannot be reclassified from user-editable friendly text.
    public static bool TryParseEndpointIdentity(string? interfaceName, string friendlyName, bool isCapture,
        out VirtualDeviceRole role, out int index)
    {
        bool recognized = TryParse(string.IsNullOrWhiteSpace(interfaceName) ? friendlyName : interfaceName, out role, out index);
        return recognized && (role == VirtualDeviceRole.Bus) == isCapture;
    }

    /// <summary>Updates only generated labels and recognized virtual aliases from older profiles.</summary>
    public static void NormalizeLegacyConfigurationNames(MixerConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        foreach (var input in configuration.Inputs)
        {
            if (TryParse(input.ExpectedDeviceName, out var role, out int index))
                input.ExpectedDeviceName = GetName(role, index);
            for (int number = 1; number <= 10; number++)
                if (input.Name == $"虚拟输入 {number:00}" || input.Name == $"虚拟输入 {number}" || input.Name == $"Auralis Input {number:00}")
                {
                    input.Name = GetInputName(number);
                    break;
                }
        }
        foreach (var output in configuration.Outputs)
            for (int number = 1; number <= 10; number++)
                if (output.Name == $"输出总线 {number:00}" || output.Name == $"输出总线 {number}" ||
                    output.Name == $"虚拟总线 {number}" || output.Name == $"Auralis Bus {number:00}")
                {
                    output.Name = GetBusName(number);
                    break;
                }
    }

    private static bool TryParseAdapterName(string name, out VirtualDeviceRole role, out int index)
    {
        role = default; index = 0;
        string suffix;
        if (name.StartsWith("虚拟输入 ", StringComparison.Ordinal))
        {
            role = VirtualDeviceRole.Input; suffix = name[5..];
        }
        else if (name.StartsWith("虚拟总线 ", StringComparison.Ordinal))
        {
            role = VirtualDeviceRole.Bus; suffix = name[5..];
        }
        else if (name.StartsWith("Auralis Input ", StringComparison.OrdinalIgnoreCase))
        {
            role = VirtualDeviceRole.Input; suffix = name[14..];
        }
        else if (name.StartsWith("Auralis Output ", StringComparison.OrdinalIgnoreCase))
        {
            role = VirtualDeviceRole.Bus; suffix = name["Auralis Output ".Length..];
        }
        else if (name.StartsWith("Auralis Bus ", StringComparison.OrdinalIgnoreCase))
        {
            role = VirtualDeviceRole.Bus; suffix = name[12..];
        }
        else return false;
        if (suffix.Length is < 1 or > 2 || suffix.Any(character => character is < '0' or > '9') ||
            !int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out index) || index is < 1 or > 10)
        {
            role = default; index = 0; return false;
        }
        return true;
    }
}
