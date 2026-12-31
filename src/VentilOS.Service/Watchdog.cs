using System.Diagnostics;

namespace VentilOS.Service;

/// <summary>
/// Segundo proceso que vigila al servicio. Si el servicio se cierra de golpe o deja de responder, lo cierra
/// y pone a salvo los ventiladores. Windows vuelve a iniciar el servicio después.
/// </summary>
public static class Watchdog
{
    public const string Argument = "vigilar";
    private const string End = "fin", Fine = "bien", Busy = "detectando";
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(12);
    /// <summary>Volver a detectar todos los componentes puede tardar mucho en algunos equipos.</summary>
    private static readonly TimeSpan LongSilence = TimeSpan.FromMinutes(2);

    /// <summary>Lado del vigilante.</summary>
    /// <param name="stopService">Cierra el servicio si sigue abierto.</param>
    public static int Run(TextReader input, Action stopService, Action recover, TimeSpan? silence = null)
    {
        var usual = silence ?? Silence;
        var limit = usual;
        var line = Read(input);
        while (true)
        {
            // Dos esperas: al despertar el equipo, la primera vence antes de que el servicio pueda hablar.
            if (line.Wait(limit) || line.Wait(usual))
            {
                if (line.Result == End) return 0;
                if (line.Result is { } text)
                {
                    limit = text == Busy ? LongSilence : usual;
                    line = Read(input);
                    continue;
                }
            }

            stopService();
            recover();
            return 1;
        }
    }

    /// <summary>En un hilo propio: con el equipo muy cargado, los hilos compartidos tardan y parecería silencio.</summary>
    private static Task<string?> Read(TextReader input) =>
        Task.Factory.StartNew(input.ReadLine, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public static void Stop(int servicePid)
    {
        using var service = Find(servicePid);
        // El número pudo pasar a otro programa: solo se cierra si es este mismo.
        using var self = Process.GetCurrentProcess();
        if (service is null || service.ProcessName != self.ProcessName) return;
        service.Kill();
        service.WaitForExit(TimeSpan.FromSeconds(10));
    }

    private static Process? Find(int pid)
    {
        try
        {
            return Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Lado del servicio: mantiene vivo al vigilante y le avisa de que todo va bien.</summary>
    public sealed class Link : IDisposable
    {
        private static readonly TimeSpan WriteLimit = TimeSpan.FromSeconds(2);
        private Process? _process;

        /// <summary>Sin vigilante no se mueve ningún ventilador.</summary>
        /// <exception cref="IOException">No se pudo iniciar.</exception>
        public void Ensure()
        {
            if (_process is { HasExited: false }) return;
            _process?.Dispose();
            try
            {
                _process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [Argument, Environment.ProcessId.ToString()])
                {
                    RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true,
                }) ?? throw new IOException("No se pudo iniciar el vigilante.");
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                throw new IOException("No se pudo iniciar el vigilante.", e);
            }

            Say(Fine);
        }

        public void Alive() => Say(Fine);

        public void Detecting() => Say(Busy);

        public void Dispose()
        {
            Say(End);
            _process?.Dispose();
            _process = null;
        }

        private void Say(string line)
        {
            if (_process is not { HasExited: false } process) return;
            try
            {
                var sent = Task.Run(() =>
                {
                    process.StandardInput.WriteLine(line);
                    process.StandardInput.Flush();
                });
                // Un vigilante que no lee está colgado: se cierra y el próximo cambio inicia otro.
                if (!sent.Wait(WriteLimit)) process.Kill();
            }
            catch (Exception e) when (e is AggregateException or InvalidOperationException or IOException)
            {
                // Se cerró. El próximo cambio de velocidad inicia otro.
            }
        }
    }
}
