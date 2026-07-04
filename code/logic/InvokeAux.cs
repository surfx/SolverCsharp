using System;
using System.Threading.Tasks;
using Gtk;

namespace SolverGemini.code.logic
{
    public static class InvokeAux
    {
        private static int _mainThreadId = -1;

        public static void Initialize()
        {
            _mainThreadId = Environment.CurrentManagedThreadId;
        }

        public static bool IsGuiThread => _mainThreadId != -1 && Environment.CurrentManagedThreadId == _mainThreadId;

        public static void Access(System.Action action)
        {
            if (IsGuiThread) {
                try { action(); } catch(Exception ex) { Logger.Error("InvokeAux: Erro na UI Thread", ex); }
            }
            else {
                // GLib.Idle.Add é mais estável que Application.Invoke em alguns drivers de Linux
                GLib.Idle.Add(() => {
                    try { action(); } catch(Exception ex) { Logger.Error("InvokeAux: Erro no Idle Task", ex); }
                    return false;
                });
            }
        }

        public static async Task AccessAsync(System.Action action)
        {
            if (IsGuiThread) {
                try { action(); } catch(Exception ex) { Logger.Error("InvokeAux: Erro na UI Thread (Async)", ex); }
            }
            else {
                var tcs = new TaskCompletionSource<bool>();
                GLib.Idle.Add(() => {
                    try {
                        action();
                        tcs.SetResult(true);
                    } catch (Exception ex) {
                        Logger.Error("InvokeAux: Erro no Idle Task (Async)", ex);
                        tcs.SetException(ex);
                    }
                    return false;
                });
                await tcs.Task;
            }
        }
    }
}
