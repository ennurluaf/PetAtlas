using PetAtlas.Pages;

namespace PetAtlas;

/// <summary>
/// Pages that are opened on top of a tab (not tabs themselves).
/// Call Routes.Register() once in the AppShell constructor.
/// </summary>
public static class Routes
{
    public const string Document = "document";
    public const string Pet = "pet";
    public const string PetEdit = "petedit";
    public const string CalendarEvent = "calendar-event";

    public static void Register()
    {
        Routing.RegisterRoute(Document, typeof(DocumentViewerPage));
        Routing.RegisterRoute(Pet, typeof(PetDetailPage));
        Routing.RegisterRoute(PetEdit, typeof(PetEditPage));
        Routing.RegisterRoute(CalendarEvent, typeof(CalendarEventPage));
    }
}
