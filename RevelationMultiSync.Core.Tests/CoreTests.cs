using RevelationMultiSync.Core.Models;
using RevelationMultiSync.Core.Services;

namespace RevelationMultiSync.Core.Tests;

public class AccountStoreTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), $"acct_{Guid.NewGuid():N}.dat");

    [Fact]
    public void Account_round_trips_through_dpapi()
    {
        string path = TempFile();
        try
        {
            var store = new AccountStore(path);
            store.Add(new Account { Name = "t1", User = "testuser", Password = "S3cret!pw", Cid = 0 });
            store.Save();

            var reopened = new AccountStore(path);
            reopened.Load();
            Account? acct = reopened.Get("t1");

            Assert.NotNull(acct);
            Assert.Equal("S3cret!pw", acct!.Password);
            Assert.Equal("testuser", acct.User);
            Assert.False(string.IsNullOrEmpty(acct.Tid));

            string onDisk = File.ReadAllText(path);
            Assert.DoesNotContain("S3cret!pw", onDisk);   // plaintext must never hit disk
            Assert.Contains("password_enc", onDisk);       // encrypted field present
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Add_duplicate_name_throws()
    {
        var store = new AccountStore(TempFile());
        store.Add(new Account { Name = "a", User = "u" });
        Assert.Throws<InvalidOperationException>(() => store.Add(new Account { Name = "a", User = "u2" }));
    }

    [Fact]
    public void Update_and_delete_work()
    {
        var store = new AccountStore(TempFile());
        store.Add(new Account { Name = "a", User = "u" });
        store.Update("a", new Account { Name = "a", User = "u2", Password = "p" });
        Assert.Equal("u2", store.Get("a")!.User);
        Assert.True(store.Delete("a"));
        Assert.Null(store.Get("a"));
    }

    [Fact]
    public void Missing_file_loads_empty()
    {
        var store = new AccountStore(TempFile());
        store.Load();
        Assert.Empty(store.List());
    }
}

public class SettingsServiceTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), $"settings_{Guid.NewGuid():N}.json");

    [Fact]
    public void Round_trips_and_keeps_defaults()
    {
        string path = TempFile();
        try
        {
            var svc = new SettingsService(path);
            svc.Load();  // no file -> defaults (from config.py DEFAULTS)
            Assert.True(svc.Settings.SyncMouseMove);
            Assert.Equal("AutoSync {n}", svc.Settings.RenamePattern);
            Assert.Equal(4, svc.Settings.Layout.Columns);

            svc.Settings.TitleFilter = "revelation";
            svc.Settings.Layout.Columns = 3;
            svc.Save();

            var reopened = new SettingsService(path);
            reopened.Load();
            Assert.Equal("revelation", reopened.Settings.TitleFilter);
            Assert.Equal(3, reopened.Settings.Layout.Columns);
            Assert.Contains("title_filter", File.ReadAllText(path));  // snake_case on disk
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Loads_python_style_snake_case_json()
    {
        string path = TempFile();
        try
        {
            File.WriteAllText(path,
                "{ \"include_all_windows\": true, \"move_hz\": 120, \"layout\": { \"columns\": 2 } }");
            var svc = new SettingsService(path);
            svc.Load();
            Assert.True(svc.Settings.IncludeAllWindows);
            Assert.Equal(120, svc.Settings.MoveHz);
            Assert.Equal(2, svc.Settings.Layout.Columns);
            Assert.True(svc.Settings.SyncMouseMove);  // default kept for keys absent in the file
        }
        finally { File.Delete(path); }
    }
}
