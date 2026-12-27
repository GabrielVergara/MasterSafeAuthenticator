// File:    MasterSafeAutofillService.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Android.App;
using Android.Content;
using Android.OS;
using Android.Service.Autofill;
using Android.Widget;
using MasterSafe.Core;

namespace MasterSafe.Android;

/// <summary>
/// Android's autofill: on a sign-in screen it offers Mobile.Services.Loc.T("Fill with MasterSafe"). Nothing is read from the vault here; choosing
/// the offer opens <see cref="AutofillActivity"/>, which asks for the fingerprint or PIN and the password to fill. Nothing is
/// saved from other apps.
/// </summary>
[Service(Name = "io.github.gabrielvergara.mastersafe.AutofillService", Label = "MasterSafe", Permission = "android.permission.BIND_AUTOFILL_SERVICE", Exported = true)]
[IntentFilter(["android.service.autofill.AutofillService"])]
[MetaData("android.autofill", Resource = "@xml/autofill_service")]
public sealed class MasterSafeAutofillService : AutofillService
{
    private static int _request;

    public override void OnFillRequest(FillRequest request, CancellationSignal cancellationSignal, FillCallback callback)
    {
        try
        {
            if (request.FillContexts is not { Count: > 0 } contexts || contexts[^1].Structure is not { } structure
                || AutofillFields.Find(structure) is not { } fields || fields.Package == PackageName)
            {
                callback.OnSuccess(null);
                return;
            }

            // Inline suggestions: the offer above the keyboard, when the keyboard asks for it (Android 11 and later).
            var specs = OperatingSystem.IsAndroidVersionAtLeast(30) ? request.InlineSuggestionsRequest?.InlinePresentationSpecs : null;
            var response = new FillResponse.Builder();
            var index = 0;
            if (fields.HasSignIn)
            {
                response.AddDataset(Offer(fields, Mobile.Services.Loc.T("Fill with MasterSafe"), specs, index++));
            }

            // A new or changed password typed here may be saved afterwards: Android asks first, then MasterSafe does.
            if (fields.Password is { } passwordId)
            {
                var ids = fields.User is { } userId ? new[] { userId, passwordId } : new[] { passwordId };
                var types = fields.User is null ? SaveDataType.Password : SaveDataType.Password | SaveDataType.Username;
                response.SetSaveInfo(new SaveInfo.Builder(types, ids).Build()!);
            }

            if (fields.Code is not null)
            {
                response.AddDataset(Offer(fields with { ForCode = true }, Mobile.Services.Loc.T("Fill the code with MasterSafe"), specs, index));
            }

            callback.OnSuccess(response.Build());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Mobile.Services.CrashLog.Write(ex);
            callback.OnSuccess(null);
        }
    }

    // One offer that needs the person first; what AutofillActivity sends back is filled in at once. Nothing is read from
    // the vault for it.
    private Dataset Offer(AutofillFields fields, string text, IList<global::Android.Widget.Inline.InlinePresentationSpec>? specs, int index)
    {
        var intent = new Intent(this, typeof(AutofillActivity));
        fields.WriteTo(intent);

        // Android adds the screen's details to this intent, so it must be mutable.
        var flags = PendingIntentFlags.CancelCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
        var pending = PendingIntent.GetActivity(this, Interlocked.Increment(ref _request), intent, flags)!;
        var menu = new RemoteViews(PackageName, Resource.Layout.autofill_offer);
        menu.SetTextViewText(Resource.Id.autofill_offer_text, text);
        var inline = OperatingSystem.IsAndroidVersionAtLeast(30) ? InlineOffer(text, specs, index) : null;
#pragma warning disable CA1422, CS0618 // The Presentations form is Android 13 only.
        var dataset = new Dataset.Builder(menu).SetAuthentication(pending.IntentSender);
        foreach (var id in fields.Ids)
        {
            if (inline is not null && OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                dataset.SetValue(id, null, menu, inline);
            }
            else
            {
                dataset.SetValue(id, null);
            }
        }
#pragma warning restore CA1422, CS0618
        return dataset.Build();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
    private InlinePresentation? InlineOffer(string text, IList<global::Android.Widget.Inline.InlinePresentationSpec>? specs, int index)
    {
        if (specs is not { Count: > 0 })
        {
            return null;
        }

        var spec = specs[Math.Min(index, specs.Count - 1)];
        if (!AndroidX.AutoFill.Inline.UiVersions.GetVersions(spec.Style).Contains(AndroidX.AutoFill.Inline.UiVersions.InlineUiVersion1))
        {
            return null;
        }

        // Shown when the person holds the suggestion: it opens MasterSafe, nothing else.
        var attribution = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(MainActivity)), PendingIntentFlags.Immutable)!;
        if (AndroidX.AutoFill.Inline.V1.InlineSuggestionUi.NewContentBuilder(attribution).SetTitle(text)
            .SetStartIcon(global::Android.Graphics.Drawables.Icon.CreateWithResource(this, Resource.Mipmap.appicon)!).Build()
            is not AndroidX.AutoFill.Inline.V1.InlineSuggestionUi.Content { Slice: { } slice })
        {
            return null;
        }

        return new InlinePresentation(slice, spec, false);
    }

    /// <summary>
    /// The person said yes to Android's "Save to MasterSafe?": MasterSafe shows what it will save and asks for the
    /// fingerprint or PIN before anything is written. The password stays in this app's memory meanwhile.
    /// </summary>
    public override void OnSaveRequest(SaveRequest request, SaveCallback callback)
    {
        try
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(28) || request.FillContexts is not { Count: > 0 } contexts
                || contexts[^1].Structure is not { } structure || AutofillFields.Find(structure) is not { Password: not null } fields
                || fields.Package == PackageName)
            {
                callback.OnSuccess();
                return;
            }

            var password = AutofillFields.TextOf(structure, fields.Password);
            if (password.Length == 0)
            {
                callback.OnSuccess();
                return;
            }

            var user = AutofillFields.TextOf(structure, fields.User).Trim();
            var site = fields.WebDomain is { Length: > 0 } domain ? domain : null;
            var title = site ?? AppName(fields.Package);
            var url = site is not null ? "https://" + site
                : fields.Package.Length > 0 ? Mobile.Services.Autofill.AppAddress(fields.Package) : string.Empty;
            var token = PendingSave.Put(new PendingSave(title, user, SecretText.From(password), url, fields.Target));
            // Opened here, not through an IntentSender: Android hands that to the app being signed into, which has
            // often closed its sign-in screen by now, so nothing would open. An autofill service may start it itself.
            var intent = new Intent(this, typeof(AutofillActivity)).PutExtra(AutofillActivity.SaveKey, token)
                .AddFlags(ActivityFlags.NewTask);
            StartActivity(intent);
            callback.OnSuccess();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Mobile.Services.CrashLog.Write(ex);
            callback.OnSuccess();
        }
    }

    // The app's name as the phone shows it, else its package name.
    private string AppName(string package)
    {
        try
        {
            var info = PackageManager!.GetApplicationInfo(package, 0);
            return PackageManager.GetApplicationLabel(info)?.ToString() is { Length: > 0 } label ? label : package;
        }
        catch (global::Android.Content.PM.PackageManager.NameNotFoundException)
        {
            return package;
        }
    }
}
