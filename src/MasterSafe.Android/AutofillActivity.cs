// File:    AutofillActivity.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Android.App;
using Android.Content;
using Android.OS;
using Android.Service.Autofill;
using Android.Views;
using Android.Views.Autofill;
using Android.Widget;
using MasterSafe.Core;
using MasterSafe.Mobile.Services;

namespace MasterSafe.Android;

/// <summary>
/// Asks for the fingerprint or the phone's PIN, opens the vault, and lets the person pick what to fill into the other app
/// or site: a password, or a sign-in code (shown too, to type it on another device). Or, for a sign-in typed there, saves
/// it after the person says so. Only what is picked goes back to Android. The vault key is wiped right after opening,
/// and what was read is dropped when this screen closes; it closes when the person leaves it.
/// </summary>
// Opened for a result by the other app, so it must stay in that app's task (a single-instance screen could not answer).
[Activity(Theme = "@android:style/Theme.DeviceDefault.Dialog.NoActionBar", Exported = false, ExcludeFromRecents = true,
    TaskAffinity = "")] // Its own task, so saving does not bring the main screen forward.
public sealed class AutofillActivity : Activity
{
    internal const string SaveKey = "mastersafe.save";

    private AutofillFields? _fields;
    private PendingSave? _save;
    private IReadOnlyList<PasswordEntry> _all = [];
    private IReadOnlyList<PasswordEntry> _shown = [];
    private IReadOnlyList<OtpAccount> _allCodes = [];
    private IReadOnlyList<OtpAccount> _shownCodes = [];
    private TextView? _status;
    private EditText? _search;
    private Button? _showAll;
    private Button? _close;
    private Button? _confirm;
    private ListView? _list;
    private bool _prompting;
    private readonly Handler _ticker = new(Looper.MainLooper!);

    private bool ForCode => _fields?.ForCode == true;

    /// <summary>Drops taps that came through another app's window covering this screen.</summary>
    public override bool DispatchTouchEvent(MotionEvent? ev) => ScreenGuard.Blocks(this, ev) || base.DispatchTouchEvent(ev);

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        ScreenGuard.Protect(this);
        base.OnCreate(savedInstanceState);
        _save = PendingSave.Take(Intent?.GetStringExtra(SaveKey));
        _fields = _save is null ? AutofillFields.ReadFrom(Intent) : null;
        if (_fields is null && _save is null)
        {
            Finish();
            return;
        }

        var pad = (int)(20 * (Resources?.DisplayMetrics?.Density ?? 2));
        var layout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        layout.SetPadding(pad, pad, pad, pad);
        // MasterSafe's icon beside the title, so it is clear the list comes from MasterSafe.
        var title = new TextView(this) { Text = "MasterSafe", TextSize = 20, Gravity = GravityFlags.CenterVertical };
        if (Resources?.GetDrawable(Resource.Mipmap.appicon, Theme) is { } icon)
        {
            var size = (int)(32 * (Resources.DisplayMetrics?.Density ?? 2));
            icon.SetBounds(0, 0, size, size);
            title.SetCompoundDrawablesRelative(icon, null, null, null);
            title.CompoundDrawablePadding = pad / 2;
        }

        layout.AddView(title);
        _status = new TextView(this);
        _status.SetPadding(0, pad / 2, 0, pad / 2);
        layout.AddView(_status);
        _search = new EditText(this) { Hint = Loc.T("Search"), Visibility = ViewStates.Gone };
        _search.SetSingleLine(true);
        _search.TextChanged += (_, _) => ShowList();
        layout.AddView(_search);
        _list = new ListView(this);
        _list.ItemClick += (_, e) => Pick(e.Position);
        layout.AddView(_list, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        _showAll = new Button(this) { Text = Loc.T(ForCode ? "Show all codes" : "Show all passwords"), Visibility = ViewStates.Gone };
        _showAll.Click += (_, _) => ShowAll();
        layout.AddView(_showAll);
        _confirm = new Button(this) { Text = Loc.T("Save"), Visibility = ViewStates.Gone };
        _confirm.Click += (_, _) => _ = SaveAsync();
        layout.AddView(_confirm);
        _close = new Button(this) { Text = Loc.T("Cancel") };
        _close.Click += (_, _) => Finish();
        layout.AddView(_close);
        SetContentView(layout);
        Window?.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);

        if (_save is { } save)
        {
            // Nothing is opened until the person says yes.
            _status.Text = string.Format(System.Globalization.CultureInfo.CurrentCulture,
                Loc.T("Save the password for {0} in MasterSafe?"), Where(save));
            _confirm.Visibility = ViewStates.Visible;
            return;
        }

        _status.Text = string.Format(System.Globalization.CultureInfo.CurrentCulture,
            Loc.T(ForCode ? "Fill the sign-in code into {0}" : "Fill a password into {0}"), _fields!.Target);
        _ = OpenAsync();
    }

    protected override void OnStop()
    {
        base.OnStop();
        if (!_prompting && !IsFinishing)
        {
            Finish(); // Left for another app: nothing stays open.
        }
    }

    protected override void OnDestroy()
    {
        _ticker.RemoveCallbacksAndMessages(null);
        _all = _shown = [];
        _allCodes = _shownCodes = [];
        _save = null;
        if (OperatingSystem.IsAndroidVersionAtLeast(30) && AndroidQuickUnlock.PromptHost == this)
        {
            AndroidQuickUnlock.PromptHost = null;
        }

        base.OnDestroy();
    }

    private void StartPrompt()
    {
        _prompting = true;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            AndroidQuickUnlock.PromptHost = this;
        }
    }

    private async Task OpenAsync()
    {
        var platform = new AndroidPlatform(this);
        StartPrompt();
        AutofillVault opened;
        try
        {
            opened = await Autofill.OpenAsync(platform.DataFolder, platform.QuickUnlock);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CrashLog.Write(ex);
            Say(Loc.T("The vault could not be opened. Open MasterSafe and try again."));
            return;
        }
        finally
        {
            _prompting = false;
        }

        if (!Opened(opened.Result))
        {
            return;
        }

        var fields = _fields!;
        if (ForCode)
        {
            _allCodes = opened.Accounts;
            _shownCodes = SiteCodes.ForSite(_allCodes, fields.WebDomain, fields.Package);
            TickCodes();
        }
        else
        {
            _all = opened.Passwords;
            _shown = Autofill.Matches(_all, fields.WebDomain, fields.Package);
        }

        var found = ForCode ? _shownCodes.Count : _shown.Count;
        if (found > 0)
        {
            _status!.Text = string.Format(System.Globalization.CultureInfo.CurrentCulture,
                Loc.T(ForCode ? "Sign-in codes for {0}:" : "Passwords for {0}:"), fields.Target);
            _showAll!.Visibility = ViewStates.Visible;
            ShowList(filter: false);
        }
        else
        {
            _status!.Text = string.Format(System.Globalization.CultureInfo.CurrentCulture,
                Loc.T(ForCode ? "No sign-in code saved for {0}. Pick one, and check that the site is the right one:"
                    : "No password saved for {0}. Pick one, and check that the site is the right one:"), fields.Target);
            ShowAll();
        }
    }

    // False, with the reason shown, when the vault did not open.
    private bool Opened(AutofillOpen result)
    {
        switch (result)
        {
            case AutofillOpen.Cancelled:
                Finish();
                return false;
            case AutofillOpen.NotSetUp:
                Say(Loc.T("To fill passwords, open MasterSafe, then More, and turn on Unlock with fingerprint or PIN."));
                return false;
            case AutofillOpen.TurnedOff:
                Say(Loc.T("The phone's fingerprints or lock changed, so fingerprint unlock was turned off. Open MasterSafe, unlock with the master password and turn it on again under More."));
                return false;
            default:
                return true;
        }
    }

    private void ShowAll()
    {
        _showAll!.Visibility = ViewStates.Gone;
        _search!.Visibility = ViewStates.Visible;
        ShowList();
    }

    private void ShowList(bool filter = true)
    {
        var text = _search?.Text?.Trim() ?? string.Empty;
        bool Has(string value) => value.Contains(text, StringComparison.CurrentCultureIgnoreCase);
        if (ForCode)
        {
            if (filter)
            {
                _shownCodes = _allCodes.Where(a => text.Length == 0 || Has(a.Issuer) || Has(a.Label))
                    .OrderBy(a => a.Issuer, StringComparer.CurrentCultureIgnoreCase).ToList();
            }

            ShowLines(_shownCodes.Select(CodeLine));
            return;
        }

        if (filter)
        {
            _shown = _all.Where(e => text.Length == 0 || Has(e.Title) || Has(e.UserName) || Has(e.Url))
                .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        ShowLines(_shown.Select(e => e.UserName.Length > 0 ? $"{e.Title}\n{e.UserName}" : e.Title));
    }

    private void ShowLines(IEnumerable<string> lines)
        => _list!.Adapter = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleListItem1, lines.ToList());

    // The code is shown in full, so it can also be read and typed on another device.
    private static string CodeLine(OtpAccount account)
    {
        var now = DateTimeOffset.UtcNow;
        var name = account.Label.Length > 0 ? $"{account.Issuer} ({account.Label})" : account.Issuer;
        var period = Math.Max(1, account.Period);
        var left = period - (int)(now.ToUnixTimeSeconds() % period);
        return $"{name}\n{account.GenerateCode(now)}  ·  {left} s";
    }

    // The codes change, so the list is written again every second while it is on screen.
    private void TickCodes()
    {
        if (IsFinishing || IsDestroyed)
        {
            return;
        }

        if (_list?.Adapter is not null)
        {
            var top = _list.FirstVisiblePosition;
            ShowLines(_shownCodes.Select(CodeLine));
            _list.SetSelection(top);
        }

        _ticker.PostDelayed(TickCodes, 1000);
    }

    private void Pick(int position)
    {
        if (ForCode)
        {
            if (position < _shownCodes.Count)
            {
                Fill(_shownCodes[position]);
            }
        }
        else if (position < _shown.Count)
        {
            Fill(_shown[position]);
        }
    }

    private void Say(string text)
    {
        _status!.Text = text;
        _close!.Text = Loc.T("Close");
        _confirm!.Visibility = ViewStates.Gone;
    }

    private void Fill(PasswordEntry entry)
    {
        var fields = _fields!;
        var values = new List<(AutofillId, string)>();
        if (fields.User is not null && entry.UserName.Length > 0)
        {
            values.Add((fields.User, entry.UserName));
        }

        if (fields.Password is not null)
        {
            values.Add((fields.Password, entry.Password.Reveal()));
        }

        Answer(entry.Title, values);
    }

    private void Fill(OtpAccount account)
    {
        if (_fields?.Code is { } id)
        {
            // Made now, so it is the code of this moment, without spaces.
            Answer(account.Issuer, [(id, account.GenerateCode(DateTimeOffset.UtcNow).Replace(" ", string.Empty, StringComparison.Ordinal))]);
        }
        else
        {
            Finish();
        }
    }

    private void Answer(string label, IReadOnlyList<(AutofillId Id, string Value)> values)
    {
        if (values.Count > 0)
        {
            var view = new RemoteViews(PackageName, global::Android.Resource.Layout.SimpleListItem1);
            view.SetTextViewText(global::Android.Resource.Id.Text1, label);
#pragma warning disable CA1422, CS0618 // The Presentations form is Android 13 only.
            var dataset = new Dataset.Builder(view);
            foreach (var (id, value) in values)
            {
                dataset.SetValue(id, AutofillValue.ForText(value));
            }
#pragma warning restore CA1422, CS0618

            var result = new Intent();
            result.PutExtra(AutofillManager.ExtraAuthenticationResult, dataset.Build());
            SetResult(Result.Ok, result);
        }

        Finish();
    }

    private async Task SaveAsync()
    {
        if (_save is not { } save)
        {
            return;
        }

        _confirm!.Enabled = false;

        // The app's own copy of the vault would write over this change, so it locks first.
        Mobile.App.Main?.LockNow();
        var platform = new AndroidPlatform(this);
        StartPrompt();
        AutofillOpen result;
        try
        {
            result = await Autofill.SaveAsync(platform.DataFolder, platform.QuickUnlock, save.Title, save.UserName, save.Password, save.Url, DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CrashLog.Write(ex);
            Say(Loc.T("The password could not be saved. Open MasterSafe and try again."));
            return;
        }
        finally
        {
            _prompting = false;
        }

        if (Opened(result))
        {
            Toast.MakeText(this, Loc.T("Saved in MasterSafe."), ToastLength.Short)?.Show();
            Finish();
        }
    }

    // The app's name and, when it differs, the package or site Android reported, so a look-alike name is easy to spot.
    private static string Where(PendingSave save)
    {
        var place = save.Title == save.Target ? save.Title : $"{save.Title}, {save.Target}";
        return save.UserName.Length > 0 ? $"{save.UserName} ({place})" : place;
    }
}

/// <summary>
/// A sign-in typed into another app, waiting for the person to say whether to save it. Kept only in this app's memory, for
/// at most two minutes, and handed over once: the password never goes into an intent, which Android keeps outside the app.
/// </summary>
internal sealed record PendingSave(string Title, string UserName, SecretText Password, string Url, string Target)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private static readonly Lock Gate = new();
    private static (string Token, PendingSave Save, DateTimeOffset Until)? _waiting;

    /// <summary>Keeps <paramref name="save"/> and returns the token that takes it back. A sign-in waiting before is dropped.</summary>
    public static string Put(PendingSave save)
    {
        var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        lock (Gate)
        {
            _waiting = (token, save, DateTimeOffset.UtcNow + Lifetime);
        }

        return token;
    }

    /// <summary>The sign-in for <paramref name="token"/>, once; null when it is unknown or too old.</summary>
    public static PendingSave? Take(string? token)
    {
        lock (Gate)
        {
            if (token is null || _waiting is not { } w || !string.Equals(w.Token, token, StringComparison.Ordinal))
            {
                return null;
            }

            _waiting = null;
            return DateTimeOffset.UtcNow > w.Until ? null : w.Save;
        }
    }
}
