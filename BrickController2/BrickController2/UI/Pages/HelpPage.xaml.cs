using BrickController2.UI.Services.Background;
using BrickController2.UI.Services.Dialog;
using BrickController2.UI.ViewModels;
using Microsoft.Maui.Controls;

namespace BrickController2.UI.Pages
{
    public partial class HelpPage
    {
        public HelpPage(PageViewModelBase vm, IBackgroundService backgroundService, IDialogServerHost dialogServerHost)
            : base(backgroundService, dialogServerHost)
        {
            InitializeComponent();
            AfterInitialize(vm);
        }

        private void OnNavigating(object? sender, WebNavigatingEventArgs e)
        {
            if (BindingContext is HelpPageViewModel vm && vm.TryHandleNavigation(e.Url))
            {
                e.Cancel = true;
            }
        }
    }
}
