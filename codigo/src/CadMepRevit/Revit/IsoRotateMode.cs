using System.Diagnostics;
using System.Runtime.InteropServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

namespace CadMepRevit.Revit;

/// <summary>
/// ISO-REV: girar la red recién modelada con <b>Ctrl + rueda del ratón</b> mientras siga seleccionada (pedido por el
/// usuario el 03-12-2026: «mover con el clic como ahora y girar con Ctrl + rueda»). La API de Revit no da la rueda del
/// ratón, así que se usa un enganche de ratón de Windows (WH_MOUSE_LL) que solo actúa con Ctrl pulsado, con Revit en
/// primer plano y mientras el modo está activo; cada muesca acumula un ángulo y un <see cref="ExternalEvent"/> gira lo
/// seleccionado alrededor de su bajante (el tubo vertical de la selección; si no hay, el centro de la selección).
/// El modo se apaga solo cuando la selección deja de ser la red de ISO-REV (se deselecciona o se elige otra cosa).
/// Ctrl + rueda = 1° por muesca; Ctrl + Mayús + rueda = 15° (rueda hacia delante = antihorario, como en planta).
/// </summary>
public static class IsoRotateMode
{
    public const double StepDegrees = 1;
    public const double BigStepDegrees = 15;

    private static readonly object Gate = new();
    private static readonly HashSet<long> Network = new();
    private static double _pendingDegrees;
    private static ExternalEvent? _event;
    private static IntPtr _hook = IntPtr.Zero;
    private static HookProc? _proc;   // referencia viva: si el recolector la libera, Windows llamaría a basura
    private static bool _active;

    /// <summary>
    /// Activa el modo para <paramref name="ids"/> (lo creado por ISO-REV). Hay que llamarlo desde un comando (contexto de
    /// la API), porque crea el <see cref="ExternalEvent"/>. Si ya estaba activo, añade estos elementos a los de antes.
    /// </summary>
    public static bool Start(IEnumerable<ElementId> ids)
    {
        lock (Gate)
        {
            foreach (var id in ids) Network.Add(id.Value);
            _pendingDegrees = 0;
        }
        _event ??= ExternalEvent.Create(new Handler());
        if (_hook == IntPtr.Zero)
        {
            _proc = OnMouse;
            using var module = Process.GetCurrentProcess().MainModule;
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(module?.ModuleName), 0);
        }
        _active = _hook != IntPtr.Zero;
        return _active;
    }

    /// <summary>Apaga el modo y quita el enganche (desde el hilo de Revit).</summary>
    public static void Stop()
    {
        _active = false;
        lock (Gate) { Network.Clear(); _pendingDegrees = 0; }
        if (_hook != IntPtr.Zero) { UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
    }

    // ---------------------------------------------------------------- rueda del ratón

    private static IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (code >= 0 && _active && wParam == (IntPtr)WM_MOUSEWHEEL && (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0 && RevitInFront())
            {
                var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                int delta = unchecked((short)((data.mouseData >> 16) & 0xFFFF));
                double step = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0 ? BigStepDegrees : StepDegrees;
                lock (Gate) _pendingDegrees += Math.Sign(delta) * step * Math.Max(1, Math.Abs(delta) / 120);
                _event?.Raise();
                return (IntPtr)1;   // Revit no ve esta rueda (no hace zoom mientras se gira)
            }
        }
        catch { /* nunca romper el ratón de Windows */ }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private static readonly uint ProcessId = (uint)Process.GetCurrentProcess().Id;

    private static bool RevitInFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        return pid == ProcessId;
    }

    // ---------------------------------------------------------------- giro (contexto de la API)

    private sealed class Handler : IExternalEventHandler
    {
        public string GetName() => "ISO-REV: girar con Ctrl + rueda";

        public void Execute(UIApplication app)
        {
            double degrees;
            lock (Gate) { degrees = _pendingDegrees; _pendingDegrees = 0; }
            var uidoc = app.ActiveUIDocument;
            if (uidoc?.Document is not { IsReadOnly: false } doc) { Stop(); return; }
            var selected = uidoc.Selection.GetElementIds();
            bool ours;
            lock (Gate) ours = selected.Count > 0 && selected.All(id => Network.Contains(id.Value));
            if (!ours) { Stop(); return; }   // ya no está seleccionada la red: se acaba el modo
            if (Math.Abs(degrees) < 1e-9) return;

            var center = Center(doc, selected);
            if (center is null) return;
            using var t = new Transaction(doc, $"ISO-REV: girar {degrees:0.#}°");
            t.Start();
            try
            {
                ElementTransformUtils.RotateElements(doc, selected, Line.CreateBound(center, center + XYZ.BasisZ), degrees * Math.PI / 180);
                t.Commit();
            }
            catch
            {
                if (t.GetStatus() == TransactionStatus.Started) t.RollBack();
            }
            // Que siga seleccionada (girar no la quita, pero por si acaso) y se vea al momento.
            try { uidoc.Selection.SetElementIds(selected); uidoc.RefreshActiveView(); } catch { }
        }

        /// <summary>
        /// Centro del giro: la bajante (el tubo o conducto vertical más largo de la selección; las bajadas a los aparatos
        /// son más cortas); si no hay, el centro de todo.
        /// </summary>
        private static XYZ? Center(Document doc, ICollection<ElementId> ids)
        {
            XYZ? min = null, max = null;
            Line? stack = null;
            foreach (var id in ids)
            {
                var e = doc.GetElement(id);
                if (e is Pipe or Duct && e.Location is LocationCurve { Curve: Line line } && Math.Abs(line.Direction.Z) > 0.99 &&
                    (stack is null || line.Length > stack.Length))
                    stack = line;
                if (e?.get_BoundingBox(null) is { } box)
                {
                    min = min is null ? box.Min : new XYZ(Math.Min(min.X, box.Min.X), Math.Min(min.Y, box.Min.Y), 0);
                    max = max is null ? box.Max : new XYZ(Math.Max(max.X, box.Max.X), Math.Max(max.Y, box.Max.Y), 0);
                }
            }
            if (stack is not null) return new XYZ(stack.GetEndPoint(0).X, stack.GetEndPoint(0).Y, 0);
            return min is null || max is null ? null : new XYZ((min.X + max.X) / 2, (min.Y + max.Y) / 2, 0);
        }
    }

    // ---------------------------------------------------------------- Windows

    private const int WH_MOUSE_LL = 14;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public int X, Y;
        public uint mouseData, flags, time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);
}
