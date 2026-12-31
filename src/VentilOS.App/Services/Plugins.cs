using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace VentilOS.App.Services;

/// <param name="Hash">Huella del complemento. Si cambia un archivo, hay que volver a permitirlo.</param>
public sealed record Plugin(string Id, string Name, string Description, string Path, string Hash);

/// <summary>
/// Complementos: programas aparte que corren sin privilegios y nunca hablan con el servicio. Reciben el
/// estado y solo pueden pedir un perfil que ya exista. Ver docs/COMPLEMENTOS.md.
/// </summary>
public sealed class PluginHost(string folder, Action<string> askForProfile) : IDisposable
{
    private const int MaximumLine = 4096;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, Process> _running = [];

    private sealed record Manifest(string? Name, string? Description, string? Command);

    private sealed record Request(string? Profile);

    public IReadOnlyList<Plugin> Find()
    {
        if (!Directory.Exists(folder)) return [];
        var found = new List<Plugin>();
        foreach (var path in Directory.GetDirectories(folder).Order(StringComparer.Ordinal))
        {
            try
            {
                var text = File.ReadAllText(Path.Combine(path, "plugin.json"));
                var manifest = JsonSerializer.Deserialize<Manifest>(text, Json);
                // El programa tiene que estar dentro de su carpeta.
                if (manifest is not { Name.Length: > 0, Command.Length: > 0 } || Path.GetFileName(manifest.Command) != manifest.Command) continue;
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                foreach (var file in Directory.GetFiles(path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    hash.AppendData(System.Text.Encoding.UTF8.GetBytes(Path.GetRelativePath(path, file)));
                    hash.AppendData(File.ReadAllBytes(file));
                }

                found.Add(new Plugin(Path.GetFileName(path), manifest.Name, manifest.Description ?? "", Path.Combine(path, manifest.Command), Convert.ToHexString(hash.GetHashAndReset())));
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                // Una carpeta que no es un complemento.
            }
        }

        return found;
    }

    /// <summary>Abre los permitidos y cierra los demás.</summary>
    public void Use(IReadOnlyDictionary<string, string> allowed)
    {
        foreach (var id in _running.Keys.Where(id => !allowed.ContainsKey(id)).ToArray()) Stop(id);
        foreach (var plugin in allowed.Count == 0 ? [] : Find())
            if (allowed.GetValueOrDefault(plugin.Id) == plugin.Hash && !_running.ContainsKey(plugin.Id)) Start(plugin);
    }

    public void Send(object state)
    {
        if (_running.Count == 0) return;
        var line = JsonSerializer.Serialize(state, Json);
        foreach (var (id, process) in _running.ToArray())
        {
            try
            {
                if (process.HasExited) Stop(id);
                // Sin esperar: un complemento atascado no debe detener la aplicación.
                else _ = process.StandardInput.WriteLineAsync(line).ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
            }
            catch (Exception e) when (e is InvalidOperationException or IOException)
            {
                Stop(id);
            }
        }
    }

    public void Dispose()
    {
        foreach (var id in _running.Keys.ToArray()) Stop(id);
    }

    private void Start(Plugin plugin)
    {
        try
        {
            var process = Process.Start(new ProcessStartInfo(plugin.Path)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                WorkingDirectory = Path.GetDirectoryName(plugin.Path)!,
            });
            if (process is null) return;
            process.StandardInput.AutoFlush = true;
            _running[plugin.Id] = process;
            _ = Task.Run(() => Listen(process));
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            // No se pudo abrir: se intentará la próxima vez que cambien los permisos.
        }
    }

    private async Task Listen(Process process)
    {
        try
        {
            var line = new System.Text.StringBuilder();
            var buffer = new char[1024];
            for (int read; (read = await process.StandardOutput.ReadAsync(buffer)) > 0;)
                foreach (var c in buffer.AsMemory(0, read).ToArray())
                {
                    if (c != '\n')
                    {
                        if (line.Length < MaximumLine) line.Append(c);
                        continue;
                    }

                    Read(line.ToString());
                    line.Clear();
                }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException)
        {
            // Se cerró.
        }
    }

    private void Read(string line)
    {
        try
        {
            if (JsonSerializer.Deserialize<Request>(line, Json)?.Profile is { Length: > 0 } profile) askForProfile(profile);
        }
        catch (JsonException)
        {
            // Lo que no se entiende se ignora.
        }
    }

    private void Stop(string id)
    {
        if (!_running.Remove(id, out var process)) return;
        using (process)
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception)
            {
                // Ya se había cerrado.
            }
        }
    }
}
