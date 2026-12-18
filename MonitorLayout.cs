using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopContainer
{
    internal sealed class DesktopMonitor
    {
        internal readonly string Id;
        internal readonly string Name;
        internal readonly Rectangle WorkArea;
        internal readonly bool IsPrimary;

        internal DesktopMonitor(string id, string name, Rectangle workArea, bool isPrimary)
        {
            Id = id;
            Name = name;
            WorkArea = workArea;
            IsPrimary = isPrimary;
        }

        internal static List<DesktopMonitor> ReadActive()
        {
            List<DesktopMonitor> monitors = new List<DesktopMonitor>();
            foreach (Screen screen in Screen.AllScreens)
            {
                string id = null;
                string name = screen.DeviceName;
                for (uint index = 0; ; index++)
                {
                    Win32.DISPLAY_DEVICE device = new Win32.DISPLAY_DEVICE();
                    device.Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Win32.DISPLAY_DEVICE));
                    if (!Win32.EnumDisplayDevices(screen.DeviceName, index, ref device, Win32.EDD_GET_DEVICE_INTERFACE_NAME))
                    {
                        break;
                    }
                    if ((device.StateFlags & Win32.DISPLAY_DEVICE_ACTIVE) != 0 && !string.IsNullOrEmpty(device.DeviceId))
                    {
                        id = device.DeviceId;
                        if (!string.IsNullOrWhiteSpace(device.DeviceString)) name = device.DeviceString;
                        break;
                    }
                }
                if (id == null) Trace.TraceWarning("No monitor device interface ID for {0}.", screen.DeviceName);
                monitors.Add(new DesktopMonitor(id, name, screen.WorkingArea, screen.Primary));
            }
            return monitors;
        }

        internal static string GetSetupKey(IList<DesktopMonitor> monitors)
        {
            if (monitors.Count == 0) return null;
            List<string> ids = new List<string>(monitors.Count);
            foreach (DesktopMonitor monitor in monitors)
            {
                if (string.IsNullOrEmpty(monitor.Id)) return null;
                ids.Add(monitor.Id.ToUpperInvariant());
            }
            ids.Sort(StringComparer.Ordinal);
            return string.Join("|", ids.ToArray());
        }

        internal static DesktopMonitor FindById(IList<DesktopMonitor> monitors, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (DesktopMonitor monitor in monitors)
            {
                if (string.Equals(monitor.Id, id, StringComparison.OrdinalIgnoreCase)) return monitor;
            }
            return null;
        }

        internal static DesktopMonitor GetPreferred(AppConfig config, IList<DesktopMonitor> monitors)
        {
            string key = GetSetupKey(monitors);
            string id;
            return key != null && config.PreferredMonitorBySetup.TryGetValue(key, out id)
                ? FindById(monitors, id)
                : null;
        }

        internal static bool TryMoveContainers(
            IList<ContainerModel> containers, IList<DesktopMonitor> sourceMonitors, Rectangle targetArea)
        {
            int left = int.MaxValue;
            int top = int.MaxValue;
            foreach (ContainerModel container in containers)
            {
                left = Math.Min(left, container.X);
                top = Math.Min(top, container.Y);
            }

            List<ContainerModel> planned = new List<ContainerModel>(containers.Count);
            Rectangle[] targetAreas = { targetArea };
            foreach (ContainerModel container in containers)
            {
                Rectangle desired = container.Bounds;
                if (!targetArea.Contains(desired))
                {
                    Point center = new Point(desired.Left + desired.Width / 2, desired.Top + desired.Height / 2);
                    Point origin = new Point(left - 32, top - 32);
                    foreach (DesktopMonitor monitor in sourceMonitors)
                    {
                        if (monitor.WorkArea.Contains(center))
                        {
                            origin = monitor.WorkArea.Location;
                            break;
                        }
                    }
                    desired.Offset(targetArea.Left - origin.X, targetArea.Top - origin.Y);
                }

                Rectangle placed;
                if (!ContainerLayout.FindNonOverlappingPlacement(desired, planned, null, targetAreas, out placed))
                {
                    return false;
                }
                planned.Add(new ContainerModel { X = placed.X, Y = placed.Y, Width = placed.Width, Height = placed.Height });
            }

            for (int i = 0; i < containers.Count; i++)
            {
                containers[i].X = planned[i].X;
                containers[i].Y = planned[i].Y;
                containers[i].Width = planned[i].Width;
                containers[i].Height = planned[i].Height;
            }
            return true;
        }
    }
}
