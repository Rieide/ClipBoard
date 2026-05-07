using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Markup.Xaml;

namespace ClipBoard.Services;

public class LocExtension : MarkupExtension
{
    public string Key { get; set; } = "";

    public LocExtension() { }

    public LocExtension(string key)
    {
        Key = key;
    }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (serviceProvider.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget target
            && target.TargetObject is AvaloniaObject ao
            && target.TargetProperty is AvaloniaProperty prop)
        {
            ao.SetValue(prop, LocalizationService.Instance[Key]);

            var weakAo = new WeakReference<AvaloniaObject>(ao);
            PropertyChangedEventHandler? handler = null;
            handler = (_, _) =>
            {
                if (weakAo.TryGetTarget(out var t))
                {
                    t.SetValue(prop, LocalizationService.Instance[Key]);
                }
                else
                {
                    LocalizationService.Instance.PropertyChanged -= handler;
                }
            };
            LocalizationService.Instance.PropertyChanged += handler;

            return LocalizationService.Instance[Key];
        }
        return LocalizationService.Instance[Key];
    }
}
