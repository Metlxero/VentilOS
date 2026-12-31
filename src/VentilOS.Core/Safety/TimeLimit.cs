namespace VentilOS.Core.Safety;

/// <summary>Para pasos que dependen de Windows y podrían no volver nunca.</summary>
public static class TimeLimit
{
    /// <summary>False si se acabó el tiempo. La acción sigue en su hilo: quien llama debe cerrar el programa.</summary>
    public static bool Run(Action action, TimeSpan limit)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception e) { error = e; }
        }) { IsBackground = true };
        thread.Start();
        if (!thread.Join(limit)) return false;
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
        return true;
    }
}
