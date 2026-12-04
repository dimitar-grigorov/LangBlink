using LangBlink.Settings;
using Microsoft.Win32;

namespace LangBlink.Tests;

// A key of its own under HKCU for one test, removed before and after. The process id keeps it apart from the same
// tests running from another folder at the same time.
internal sealed class ScratchKey : IDisposable
{
    public ScratchKey(string name)
    {
        Path = $@"Software\LangBlink.unit-tests.{Environment.ProcessId}.{name}";
        Dispose();
    }

    public string Path { get; }

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(Path, throwOnMissingSubKey: false);

    public RegistryKey Open(string subkey = "") =>
        Registry.CurrentUser.CreateSubKey(subkey.Length > 0 ? Path + @"\" + subkey : Path);

    public bool Exists(string subkey)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(Path + @"\" + subkey);
        return key is not null;
    }

    // The value names of the key or a subkey, sorted; none when it does not exist.
    public string[] Names(string subkey = "")
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(subkey.Length > 0 ? Path + @"\" + subkey : Path);
        return key is null ? [] : [.. key.GetValueNames().Order(StringComparer.Ordinal)];
    }

    public object? Value(string name, string subkey = "")
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(subkey.Length > 0 ? Path + @"\" + subkey : Path);
        return key?.GetValue(name);
    }
}

// The stored values in memory, for migration steps.
internal sealed class MemoryBag : ISettingsBag
{
    public Dictionary<string, uint> Values { get; } = [];

    // Called before each write: a test throws from it to stand in for a crash.
    public Action<string>? BeforeWrite { get; set; }

    public uint this[string name]
    {
        get => Values[name];
        set => Values[name] = value;
    }

    public bool TryRead(string name, out uint value) => Values.TryGetValue(name, out value);

    public void Write(string name, uint value)
    {
        BeforeWrite?.Invoke(name);
        Values[name] = value;
    }

    public void Delete(string name) => Values.Remove(name);
    public string[] Names() => [.. Values.Keys];
}
