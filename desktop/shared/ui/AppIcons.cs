using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LightUi
{
    internal static class AppIcons
    {
        internal static Icon Load(bool recording, Size size)
        {
            string name = recording ? "LightTools.RecordingIcon" : "LightTools.AppIcon";
            using (Stream stream = typeof(AppIcons).Assembly.GetManifestResourceStream(name))
                return stream == null ? null : new Icon(stream, size);
        }

        internal static void SetWindowIcon(Form form)
        {
            Icon icon = Load(false, SystemInformation.IconSize);
            if (icon == null) return;
            form.Icon = icon;
            form.Disposed += delegate { icon.Dispose(); };
        }
    }
}
