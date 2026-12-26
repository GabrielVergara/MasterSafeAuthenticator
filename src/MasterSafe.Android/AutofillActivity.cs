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
/// Asks for the fingerprint or the phone's PIN, opens the vault, and lets the person pick the password to fill into the
/// other app or site. Only the picked user name and password go back to Android. The vault key is wiped right after
/// opening, and the passwords are dropped when this screen closes; it closes when the person leaves it.
/// </summary>
// Opened for a result by the other app, so it must stay in that app's task (a single-instance screen could not answer).
[Activity(Theme = "@android:style/Theme.DeviceDefault.Dialog.NoActionBar", Exported = false, ExcludeFromRecents = true)]
public sealed class AutofillActivity : Activity
{
    private AutofillFields? _fields;
    private IReadOnlyList<PasswordEntry> _all = [];
    private IReadOnlyList<PasswordEntry> _shown = [];
    private TextView? _status;
    private EditText? _search;
    private Button? _showAll;
    private Button? _close;
    private ListView? _list;
    private bool _prompting;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Window?.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);
        base.OnCreate(savedInstanceState);
        _fields = AutofillFields.ReadFrom(Intent);
        if (_fields is null)
        {
            Finish();
            return;
        }

        var pad = (int)(20 * (Resources?.DisplayMetrics?.Density ?? 2));
        var layout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        layout.SetPadding(pad, pad, pad, pad);
        layout.AddView(new TextView(this) { Text = "MasterSafe", TextSize = 20 });
        _status = new TextView(this) { Text = string.Format(Loc.T("Fill a password into {0}"), _fields.Target) };
        _status.SetPadding(0, pad / 2, 0, pad / 2);
        layout.AddView(_status);
        _search = new EditText(this) { Hint = Loc.T("Search"), Visibility = ViewStates.Gone };
        _search.SetSingleLine(true);
        _search.TextChanged += (_, _) => Show(Filter(_all));
        layout.AddView(_search);
        _list = new ListView(this);
        _list.ItemClick += (_, e) => Fill(_shown[e.Position]);
        layout.AddView(_list, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        _showAll = new Button(this) { Text = Loc.T("Show all passwords"), Visibility = ViewStates.Gone };
        _showAll.Click += (_, _) => ShowAll();
        layout.AddView(_showAll);
        _close = new Button(this) { Text = Loc.T("Cancel") };
        _close.Click += (_, _) => Finish();
        layout.AddView(_close);
        SetContentView(layout);
        Window?.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);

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
        _all = _shown = [];
        if (OperatingSystem.IsAndroidVersionAtLeast(30) && AndroidQuickUnlock.PromptHost == this)
        {
            AndroidQuickUnlock.PromptHost = null;
        }

        base.OnDestroy();
    }

    private async Task OpenAsync()
    {
        var platform = new AndroidPlatform(this);
        _prompting = true;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            AndroidQuickUnlock.PromptHost = this;
        }

        (AutofillOpen Result, IReadOnlyList<PasswordEntry> Passwords) opened;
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

        switch (opened.Result)
        {
            case AutofillOpen.Cancelled:
                Finish();
                return;
            case AutofillOpen.NotSetUp:
                Say(Loc.T("To fill passwords, open MasterSafe, then More, and turn on Unlock with fingerprint or PIN."));
                return;
            case AutofillOpen.TurnedOff:
                Say(Loc.T("The phone's fingerprints or lock changed, so fingerprint unlock was turned off. Open MasterSafe, unlock with the master password and turn it on again under More."));
                return;
        }

        _all = opened.Passwords;
        var matches = Autofill.Matches(_all, _fields!.WebDomain, _fields.Package);
        if (matches.Count > 0)
        {
            _status!.Text = string.Format(Loc.T("Passwords for {0}:"), _fields.Target);
            _showAll!.Visibility = ViewStates.Visible;
            Show(matches);
        }
        else
        {
            _status!.Text = string.Format(Loc.T("No password saved for {0}. Pick one, and check that the site is the right one:"), _fields.Target);
            ShowAll();
        }
    }

    private void ShowAll()
    {
        _showAll!.Visibility = ViewStates.Gone;
        _search!.Visibility = ViewStates.Visible;
        Show(Filter(_all));
    }

    private IReadOnlyList<PasswordEntry> Filter(IReadOnlyList<PasswordEntry> entries)
    {
        var text = _search?.Text?.Trim() ?? string.Empty;
        return entries
            .Where(e => text.Length == 0 || e.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || e.UserName.Contains(text, StringComparison.CurrentCultureIgnoreCase) || e.Url.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void Show(IReadOnlyList<PasswordEntry> entries)
    {
        _shown = entries;
        var lines = entries.Select(e => e.UserName.Length > 0 ? $"{e.Title}\n{e.UserName}" : e.Title).ToList();
        _list!.Adapter = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleListItem1, lines);
    }

    private void Say(string text)
    {
        _status!.Text = text;
        _close!.Text = Loc.T("Close");
    }

    private void Fill(PasswordEntry entry)
    {
        var fields = _fields!;
        var label = new RemoteViews(PackageName, global::Android.Resource.Layout.SimpleListItem1);
        label.SetTextViewText(global::Android.Resource.Id.Text1, entry.Title);
#pragma warning disable CA1422, CS0618 // The Presentations form is Android 13 only.
        var dataset = new Dataset.Builder(label);
        var any = false;
        if (fields.User is not null && entry.UserName.Length > 0)
        {
            dataset.SetValue(fields.User, AutofillValue.ForText(entry.UserName));
            any = true;
        }

        if (fields.Password is not null)
        {
            dataset.SetValue(fields.Password, AutofillValue.ForText(entry.Password.Reveal()));
            any = true;
        }
#pragma warning restore CA1422, CS0618

        if (any)
        {
            var result = new Intent();
            result.PutExtra(AutofillManager.ExtraAuthenticationResult, dataset.Build());
            SetResult(Result.Ok, result);
        }

        Finish();
    }
}
