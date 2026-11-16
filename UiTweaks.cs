using Microsoft.Maui.Handlers;

#if ANDROID
using Android.Content.Res;
#endif

namespace PetAtlas;

/// <summary>
/// Removes Android's underline from text fields, so they look clean inside the rounded
/// boxes used in the app. Call UiTweaks.Apply() once in MauiProgram.CreateMauiApp().
/// </summary>
public static class UiTweaks
{
    public static void Apply()
    {
#if ANDROID
        NoUnderline(EntryHandler.Mapper);
        NoUnderline(EditorHandler.Mapper);
        NoUnderline(PickerHandler.Mapper);
        NoUnderline(DatePickerHandler.Mapper);
#endif
    }

#if ANDROID
    static readonly ColorStateList NoTint = ColorStateList.ValueOf(Android.Graphics.Color.Transparent);

    // Works for any control: gets its mapper, adds a step that clears the underline tint
    static void NoUnderline<TView, THandler>(IPropertyMapper<TView, THandler> mapper)
        where TView : IElement
        where THandler : IElementHandler =>
        mapper.AppendToMapping("NoUnderline", (handler, _) =>
        {
            if (handler.PlatformView is Android.Views.View view)
                view.BackgroundTintList = NoTint;
        });
#endif
}