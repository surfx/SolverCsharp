using System;
using System.Threading.Tasks;
using Avalonia.Threading;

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
                Dispatcher.UIThread.Post(() => {
                    try { action(); } catch(Exception ex) { Logger.Error("InvokeAux: Erro no Dispatcher", ex); }
                });
            }
        }

        public static async Task AccessAsync(System.Action action)
        {
            if (IsGuiThread) {
                try { action(); } catch(Exception ex) { Logger.Error("InvokeAux: Erro na UI Thread (Async)", ex); }
            }
            else {
                await Dispatcher.UIThread.InvokeAsync(() => {
                    try {
                        action();
                    } catch (Exception ex) {
                        Logger.Error("InvokeAux: Erro no Dispatcher (Async)", ex);
                        throw;
                    }
                });
            }
        }
    }
}