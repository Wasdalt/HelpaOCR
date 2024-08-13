using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace HelpaOCR.Models;

public sealed class LinuxTrayIconHost : IDisposable
{
    private const string TrayScript = @"
import os
import sys
import dbus
import dbus.service
import dbus.mainloop.glib
import gi
gi.require_version('GdkPixbuf', '2.0')
from gi.repository import GdkPixbuf, GLib

dbus.mainloop.glib.DBusGMainLoop(set_as_default=True)
session_bus = dbus.SessionBus()

try:
    watcher = session_bus.get_object('org.kde.StatusNotifierWatcher', '/StatusNotifierWatcher')
    watcher_iface = dbus.Interface(watcher, 'org.kde.StatusNotifierWatcher')
except Exception as ex:
    sys.stderr.write(f'NO_WATCHER: {ex}\n')
    sys.exit(2)

icon_path = sys.argv[1]

def load_icon_pixmap(path, size=48):
    if not path or not os.path.exists(path):
        return dbus.Array([], signature='(iiay)')
    pb = GdkPixbuf.Pixbuf.new_from_file_at_scale(path, size, size, True)
    if not pb.get_has_alpha():
        pb = pb.add_alpha(False, 0, 0, 0)
    w = pb.get_width()
    h = pb.get_height()
    stride = pb.get_rowstride()
    raw = pb.get_pixels()
    argb = bytearray(w * h * 4)
    dst = 0
    for y in range(h):
        row = y * stride
        for x in range(w):
            p = row + x * 4
            argb[dst] = raw[p + 3]
            argb[dst + 1] = raw[p]
            argb[dst + 2] = raw[p + 1]
            argb[dst + 3] = raw[p + 2]
            dst += 4
    return dbus.Array([(dbus.Int32(w), dbus.Int32(h), dbus.ByteArray(bytes(argb)))], signature='(iiay)')

MENU_ITEMS = [
    (1, 'capture', 'Сделать снимок экрана', 'standard'),
    (2, 'clipboard', 'Из буфера обмена', 'standard'),
    (3, 'open', 'Открыть изображение...', 'standard'),
    (4, None, '', 'separator'),
    (5, 'show', 'Открыть меню', 'standard'),
    (6, 'settings', 'Настройки', 'standard'),
    (7, None, '', 'separator'),
    (8, 'exit', 'Выход', 'standard'),
]

ITEM_BY_ID = {item_id: (action, label, kind) for item_id, action, label, kind in MENU_ITEMS}

def make_item_props(item_id, filter_names=None):
    if item_id == 0:
        props = {'children-display': dbus.String('submenu')}
    elif item_id in ITEM_BY_ID:
        _, label, kind = ITEM_BY_ID[item_id]
        if kind == 'separator':
            props = {
                'type': dbus.String('separator'),
                'visible': dbus.Boolean(True),
                'enabled': dbus.Boolean(True),
            }
        else:
            props = {
                'label': dbus.String(label),
                'visible': dbus.Boolean(True),
                'enabled': dbus.Boolean(True),
            }
    else:
        props = {}

    if filter_names:
        props = {k: v for k, v in props.items() if k in filter_names}
    return dbus.Dictionary(props, signature='sv')


class DBusMenuService(dbus.service.Object):
    IFACE = 'com.canonical.dbusmenu'

    def __init__(self, bus, path):
        super().__init__(bus, path)
        self._revision = dbus.UInt32(1)
        self._props = {
            'Version': dbus.UInt32(4),
            'TextDirection': dbus.String('ltr'),
            'Status': dbus.String('normal'),
            'IconThemePath': dbus.Array([], signature='s'),
        }

    @dbus.service.method(dbus.PROPERTIES_IFACE, in_signature='ss', out_signature='v')
    def Get(self, interface_name, property_name):
        if interface_name == self.IFACE and property_name in self._props:
            return self._props[property_name]
        raise dbus.exceptions.DBusException('org.freedesktop.DBus.Error.UnknownProperty')

    @dbus.service.method(dbus.PROPERTIES_IFACE, in_signature='s', out_signature='a{sv}')
    def GetAll(self, interface_name):
        if interface_name == self.IFACE:
            return dbus.Dictionary(self._props, signature='sv')
        return dbus.Dictionary({}, signature='sv')

    @dbus.service.method(IFACE, in_signature='iias', out_signature='u(ia{sv}av)')
    def GetLayout(self, parent_id, recursion_depth, property_names):
        names = set(property_names) if property_names else None
        if parent_id == 0:
            children = []
            if recursion_depth != 0:
                for item_id, _, _, _ in MENU_ITEMS:
                    node = dbus.Struct(
                        (dbus.Int32(item_id), make_item_props(item_id, names), dbus.Array([], signature='v')),
                        signature=None
                    )
                    children.append(node)
            root = dbus.Struct(
                (dbus.Int32(0), make_item_props(0, names), dbus.Array(children, signature='v')),
                signature=None
            )
            return self._revision, root

        empty = dbus.Struct(
            (dbus.Int32(parent_id), make_item_props(parent_id, names), dbus.Array([], signature='v')),
            signature=None
        )
        return self._revision, empty

    @dbus.service.method(IFACE, in_signature='aias', out_signature='a(ia{sv})')
    def GetGroupProperties(self, ids, property_names):
        names = set(property_names) if property_names else None
        out = []
        for item_id in ids:
            out.append((dbus.Int32(item_id), make_item_props(int(item_id), names)))
        return dbus.Array(out, signature='(ia{sv})')

    @dbus.service.method(IFACE, in_signature='is', out_signature='v')
    def GetProperty(self, item_id, name):
        props = make_item_props(int(item_id))
        if name in props:
            return props[name]
        raise dbus.exceptions.DBusException('org.freedesktop.DBus.Error.UnknownProperty')

    def _handle_event(self, item_id, event_id):
        if event_id == 'clicked' and int(item_id) in ITEM_BY_ID:
            action = ITEM_BY_ID[int(item_id)][0]
            if action:
                sys.stdout.write(action + '\n')
                sys.stdout.flush()

    @dbus.service.method(IFACE, in_signature='isvu', out_signature='')
    def Event(self, item_id, event_id, data, timestamp):
        self._handle_event(item_id, event_id)

    @dbus.service.method(IFACE, in_signature='a(isvu)', out_signature='ai')
    def EventGroup(self, events):
        for item_id, event_id, _data, _ts in events:
            self._handle_event(item_id, event_id)
        return dbus.Array([], signature='i')

    @dbus.service.method(IFACE, in_signature='i', out_signature='b')
    def AboutToShow(self, item_id):
        return dbus.Boolean(False)

    @dbus.service.method(IFACE, in_signature='ai', out_signature='aiai')
    def AboutToShowGroup(self, ids):
        return dbus.Array([], signature='i'), dbus.Array([], signature='i')


class StatusNotifierItemService(dbus.service.Object):
    IFACE = 'org.kde.StatusNotifierItem'

    def __init__(self, bus, path, menu_path, pixmap):
        super().__init__(bus, path)
        self._props = {
            'Category': dbus.String('ApplicationStatus'),
            'Id': dbus.String('HelpaOCR'),
            'Title': dbus.String('HelpaOCR'),
            'Status': dbus.String('Active'),
            'WindowId': dbus.Int32(0),
            'IconThemePath': dbus.String(''),
            'Menu': dbus.ObjectPath(menu_path),
            'ItemIsMenu': dbus.Boolean(False),
            'IconName': dbus.String(''),
            'IconPixmap': pixmap,
            'OverlayIconName': dbus.String(''),
            'OverlayIconPixmap': dbus.Array([], signature='(iiay)'),
            'AttentionIconName': dbus.String(''),
            'AttentionIconPixmap': dbus.Array([], signature='(iiay)'),
            'AttentionMovieName': dbus.String(''),
            'ToolTip': dbus.Struct(
                (dbus.String(''), dbus.Array([], signature='(iiay)'), dbus.String('HelpaOCR'), dbus.String('')),
                signature=None
            ),
        }

    @dbus.service.method(dbus.PROPERTIES_IFACE, in_signature='ss', out_signature='v')
    def Get(self, interface_name, property_name):
        if interface_name == self.IFACE and property_name in self._props:
            return self._props[property_name]
        raise dbus.exceptions.DBusException('org.freedesktop.DBus.Error.UnknownProperty')

    @dbus.service.method(dbus.PROPERTIES_IFACE, in_signature='s', out_signature='a{sv}')
    def GetAll(self, interface_name):
        if interface_name == self.IFACE:
            return dbus.Dictionary(self._props, signature='sv')
        return dbus.Dictionary({}, signature='sv')

    @dbus.service.method(IFACE, in_signature='ii', out_signature='')
    def Activate(self, x, y):
        sys.stdout.write('show\n')
        sys.stdout.flush()

    @dbus.service.method(IFACE, in_signature='ii', out_signature='')
    def SecondaryActivate(self, x, y):
        pass

    @dbus.service.method(IFACE, in_signature='ii', out_signature='')
    def ContextMenu(self, x, y):
        pass

    @dbus.service.method(IFACE, in_signature='is', out_signature='')
    def Scroll(self, delta, orientation):
        pass


bus_name = dbus.service.BusName(f'org.kde.StatusNotifierItem-{os.getpid()}-1', session_bus)
pixmap = load_icon_pixmap(icon_path, 48)
menu_svc = DBusMenuService(session_bus, '/MenuBar')
item_svc = StatusNotifierItemService(session_bus, '/StatusNotifierItem', '/MenuBar', pixmap)
watcher_iface.RegisterStatusNotifierItem(bus_name.get_name())

sys.stdout.write('READY\n')
sys.stdout.flush()

loop = GLib.MainLoop()

def on_stdin_hup(source, condition):
    if condition & (GLib.IO_HUP | GLib.IO_ERR):
        loop.quit()
        return False
    if condition & GLib.IO_IN:
        data = os.read(sys.stdin.fileno(), 64)
        if not data:
            loop.quit()
            return False
    return True

GLib.io_add_watch(sys.stdin.fileno(), GLib.IO_IN | GLib.IO_HUP | GLib.IO_ERR, on_stdin_hup)
loop.run()
";

    private readonly Process _process;
    private readonly CancellationTokenSource _cts = new();

    public event Action<string>? ActionInvoked;

    private LinuxTrayIconHost(Process process)
    {
        _process = process;
        _ = Task.Run(() => ReadLoopAsync(_cts.Token));
    }

    public static LinuxTrayIconHost? TryStart(string iconPath)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "python3",
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("-u");
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(TrayScript);
            startInfo.ArgumentList.Add(iconPath);

            var process = Process.Start(startInfo);
            if (process == null)
            {
                return null;
            }

            string? firstLine = process.StandardOutput.ReadLine();
            if (!string.Equals(firstLine, "READY", StringComparison.Ordinal))
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }
                }
                catch
                {
                    // Игнорируем ошибки остановки процесса
                }

                process.Dispose();
                return null;
            }

            return new LinuxTrayIconHost(process);
        }
        catch
        {
            return null;
        }
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                string? line = await _process.StandardOutput.ReadLineAsync(ct);
                if (line == null)
                {
                    break;
                }

                string trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                {
                    ActionInvoked?.Invoke(trimmed);
                }
            }
        }
        catch
        {
            // Процесс завершён
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _process.StandardInput.Close();
        }
        catch
        {
            // Игнорируем ошибку закрытия stdin
        }

        try
        {
            if (!_process.HasExited && !_process.WaitForExit(300))
            {
                _process.Kill();
            }
        }
        catch
        {
            // Игнорируем ошибку остановки процесса
        }

        _process.Dispose();
        _cts.Dispose();
    }
}
