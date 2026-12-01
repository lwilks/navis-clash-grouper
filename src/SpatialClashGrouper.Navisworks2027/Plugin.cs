using System;
using System.Windows;
using System.Windows.Interop;
using Autodesk.Navisworks.Api.Plugins;
using NwApplication = Autodesk.Navisworks.Api.Application;

namespace SpatialClashGrouper.Navisworks2027
{
    [Plugin("SpatialClashGrouper", "SCGR", DisplayName = "Spatial Clash Grouper", ToolTip = "Preview deterministic, extent-bounded spatial clash groups.")]
    [AddInPlugin(AddInLocation.AddIn)]
    public sealed class Plugin : AddInPlugin
    {
        public override int Execute(params string[] parameters)
        {
            try
            {
                var document = NwApplication.ActiveDocument;
                if (document == null || document.IsClear)
                {
                    MessageBox.Show("Open a model with existing Clash Detective tests first.", "Spatial Clash Grouper");
                    return 0;
                }
                var window = new GrouperWindow(document);
                new WindowInteropHelper(window).Owner = NwApplication.Gui.MainWindow.Handle;
                window.ShowDialog();
                return 0;
            }
            catch (Exception error)
            {
                MessageBox.Show(error.ToString(), "Spatial Clash Grouper - Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
