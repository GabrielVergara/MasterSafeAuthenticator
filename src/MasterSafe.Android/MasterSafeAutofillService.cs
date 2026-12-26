// File:    MasterSafeAutofillService.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Android.App;
using Android.Content;
using Android.OS;
using Android.Service.Autofill;
using Android.Widget;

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

            var intent = new Intent(this, typeof(AutofillActivity));
            fields.WriteTo(intent);

            // Android adds the screen's details to this intent, so it must be mutable.
            var flags = PendingIntentFlags.CancelCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
            var pending = PendingIntent.GetActivity(this, Interlocked.Increment(ref _request), intent, flags)!;
            var offer = new RemoteViews(PackageName, Resource.Layout.autofill_offer);
            offer.SetTextViewText(Resource.Id.autofill_offer_text, Mobile.Services.Loc.T("Fill with MasterSafe"));
            // One offer that needs the person first; what AutofillActivity sends back is filled in at once.
#pragma warning disable CA1422, CS0618 // The Presentations form is Android 13 only.
            var dataset = new Dataset.Builder(offer).SetAuthentication(pending.IntentSender);
            foreach (var id in fields.Ids)
            {
                dataset.SetValue(id, null);
            }

            var response = new FillResponse.Builder().AddDataset(dataset.Build()).Build();
#pragma warning restore CA1422, CS0618
            callback.OnSuccess(response);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Mobile.Services.CrashLog.Write(ex);
            callback.OnSuccess(null);
        }
    }

    public override void OnSaveRequest(SaveRequest request, SaveCallback callback) => callback.OnSuccess();
}
