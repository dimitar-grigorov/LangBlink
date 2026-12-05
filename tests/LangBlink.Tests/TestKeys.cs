using LangBlink.Settings;
using Microsoft.Win32;

namespace LangBlink.Tests;

// Each test gets its own HKCU key so setup and cleanup can run independently.
internal sealed class ScratchKey : IDisposable
{
    public ScratchKey(string name)
    {
        Path = $@"Software\LangBlink.unit-tests.{Environment.ProcessId}.{name}.{Guid.NewGuid():N}";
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

// A subkey becomes visible on its first write, as in the registry.
internal sealed class MemoryBag : ISettingsBag
{
    readonly MemoryBag? parent;
    readonly string name = "";

    public MemoryBag() { }

    MemoryBag(MemoryBag parent, string name) => (this.parent, this.name) = (parent, name);

    public Dictionary<string, uint> Values { get; } = [];
    public Dictionary<string, string> Texts { get; } = [];
    public Dictionary<string, MemoryBag> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    // Called before each write: a test throws from it to stand in for a crash.
    public Action<string>? BeforeWrite { get; set; }

    public uint this[string name]
    {
        get => Values[name];
        set => Values[name] = value;
    }

    public bool TryRead(string name, out uint value) => Values.TryGetValue(name, out value);

    public bool Write(string name, uint value)
    {
        BeforeWrite?.Invoke(name);
        Texts.Remove(name);
        Values[name] = value;
        Attach();
        return true;
    }

    public bool TryReadText(string name, out string value) => Texts.TryGetValue(name, out value!);

    public bool WriteText(string name, string value)
    {
        BeforeWrite?.Invoke(name);
        Values.Remove(name);
        Texts[name] = value;
        Attach();
        return true;
    }

    public bool Delete(string name)
    {
        Values.Remove(name);
        Texts.Remove(name);
        return true;
    }

    public string[] Names() => [.. Values.Keys, .. Texts.Keys];
    public ISettingsBag Child(string name) => Children.TryGetValue(name, out MemoryBag? child) ? child : new(this, name);
    public string[] ChildNames() => [.. Children.Keys];

    public bool DeleteChild(string name)
    {
        Children.Remove(name);
        return true;
    }

    void Attach()
    {
        if (parent is null || parent.Children.ContainsKey(name))
            return;
        parent.Children[name] = this;
        parent.Attach();
    }
}
