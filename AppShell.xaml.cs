namespace PetAtlas
{
    public partial class AppShell : Shell
    {
        public AppShell()
        {
            InitializeComponent();
            Routes.Register();
        }
    }
}
