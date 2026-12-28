using System.Security.Cryptography;
using System.Text;
using AssetManager.Client.Services;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace AssetManager.Client.Tests;

public class ConnectionSettingsTests
{
    [Theory]
    [InlineData("192.168.1.10", "5000", "http://192.168.1.10:5000")]
    [InlineData(" localhost ", "8080", "http://localhost:8080")]
    [InlineData("http://MAY-CHU/", "5000", "http://MAY-CHU:5000")]
    [InlineData("ketoan.local", "5000", "http://ketoan.local:5000")]
    public void Accepts_ip_or_host_and_port(string host, string port, string url)
    {
        Assert.Null(ConnectionSettings.Validate(host, port, out var s));
        Assert.Equal(url, s!.BaseUrl);
    }

    [Theory]
    [InlineData("", "5000")]
    [InlineData("192.168.1.300", "5000")]
    [InlineData("192.168.1", "5000")]
    [InlineData("may chu", "5000")]
    [InlineData("192.168.1.10", "0")]
    [InlineData("192.168.1.10", "70000")]
    [InlineData("192.168.1.10", "abc")]
    public void Rejects_bad_input_with_message(string host, string port)
    {
        Assert.NotNull(ConnectionSettings.Validate(host, port, out var s));
        Assert.Null(s);
    }

    [Fact]
    public void Saves_and_loads_last_connection_before_appsettings()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var saved = Path.Combine(dir, "ket-noi.json");
        var app = Path.Combine(dir, "appsettings.json");
        File.WriteAllText(app, "{ \"ServerAddress\": \"http://10.0.0.5:5001\" }");

        Assert.Equal(new ConnectionSettings("10.0.0.5", 5001), ConnectionSettings.Load(saved, app));
        new ConnectionSettings("192.168.1.20", 5000).Save(saved);
        Assert.Equal(new ConnectionSettings("192.168.1.20", 5000), ConnectionSettings.Load(saved, app));

        File.WriteAllText(saved, "không phải json");
        Assert.Equal(new ConnectionSettings("10.0.0.5", 5001), ConnectionSettings.Load(saved, app));
        Assert.Equal(ConnectionSettings.Default, ConnectionSettings.Load(Path.Combine(dir, "x.json"), Path.Combine(dir, "y.json")));
    }
}

public class UpdateManifestTests
{
    private static (string Pub, Ed25519PrivateKeyParameters Priv) NewKey()
    {
        var gen = new Ed25519KeyPairGenerator();
        gen.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var pair = gen.GenerateKeyPair();
        return (Convert.ToBase64String(((Ed25519PublicKeyParameters)pair.Public).GetEncoded()), (Ed25519PrivateKeyParameters)pair.Private);
    }

    private static string Sign(Ed25519PrivateKeyParameters key, string text)
    {
        var s = new Ed25519Signer();
        s.Init(true, key);
        var b = Encoding.UTF8.GetBytes(text);
        s.BlockUpdate(b, 0, b.Length);
        return Convert.ToBase64String(s.GenerateSignature());
    }

    private static string Json(string product, string version, string url, string sha, long size, string sig) =>
        $"{{\"product\":\"{product}\",\"version\":\"{version}\",\"url\":\"{url}\",\"sha256\":\"{sha}\",\"size\":{size},\"notes\":\"Sửa lỗi\",\"sig\":\"{sig}\"}}";

    private const string Url = "https://pub-x.r2.dev/adm/AssetManager-CapNhat-1.2.1.exe";
    private static readonly string Sha = new('a', 64);

    [Fact]
    public void Accepts_correctly_signed_manifest()
    {
        var (pub, priv) = NewKey();
        var m = UpdateManifest.Parse(Json("adm", "1.2.1", Url, Sha, 1000, Sign(priv, $"adm|1.2.1|{Sha}|{Url}")));
        Assert.Null(m.Verify(pub));
        Assert.True(m.IsNewerThan("1.2.0"));
        Assert.False(m.IsNewerThan("1.2.1"));
        Assert.False(m.IsNewerThan("1.10.0"));
    }

    [Fact]
    public void Rejects_tampered_url_version_wrong_key_or_product()
    {
        var (pub, priv) = NewKey();
        var sig = Sign(priv, $"adm|1.2.1|{Sha}|{Url}");
        Assert.NotNull(UpdateManifest.Parse(Json("adm", "1.2.1", "https://evil.example/x.exe", Sha, 1000, sig)).Verify(pub));
        Assert.NotNull(UpdateManifest.Parse(Json("adm", "9.9.9", Url, Sha, 1000, sig)).Verify(pub));
        Assert.NotNull(UpdateManifest.Parse(Json("adm", "1.2.1", Url, Sha, 1000, sig)).Verify(NewKey().Pub));
        Assert.NotNull(UpdateManifest.Parse(Json("shop", "1.2.1", Url, Sha, 1000, Sign(priv, $"shop|1.2.1|{Sha}|{Url}"))).Verify(pub));
        Assert.NotNull(UpdateManifest.Parse(Json("adm", "1.2.1", Url.Replace("https", "http"), Sha, 1000, Sign(priv, $"adm|1.2.1|{Sha}|{Url.Replace("https", "http")}"))).Verify(pub));
        Assert.NotNull(UpdateManifest.Parse(Json("adm", "1.2.1", Url, Sha, 1000, "khong-phai-base64")).Verify(pub));
    }

    [Fact]
    public void Checks_downloaded_file_size_and_hash()
    {
        var path = Path.GetTempFileName();
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes("ban cap nhat"));
        var sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        Assert.Null(new UpdateManifest("adm", "1.2.1", Url, sha, 12, "", "").CheckFile(path));
        Assert.NotNull(new UpdateManifest("adm", "1.2.1", Url, sha, 13, "", "").CheckFile(path));
        Assert.NotNull(new UpdateManifest("adm", "1.2.1", Url, Sha, 12, "", "").CheckFile(path));
    }

    /// <summary>Tệp do installer/ky-capnhat.mjs (Node) ký: phần mềm (BouncyCastle) phải đọc được, tránh lệch giữa hai bên.</summary>
    [Fact]
    public void Verifies_manifest_signed_by_release_script()
    {
        var m = UpdateManifest.Parse("{\"product\": \"adm\", \"version\": \"1.2.1\", \"url\": \"https://pub-x.r2.dev/adm/AssetManager-CapNhat-1.2.1.exe\", \"sha256\": \"535c0866c29784570408ae173a4f6bf6e49c99af5cff331a9e32138eb555d291\", \"size\": 1000, \"notes\": \"Sửa lỗi\", \"sig\": \"N7/zIKXn2Wdddg5JPWrkcm9Fbk6n607XvpJpVe0bveHG3L0gnG6H2Q7LUZHCZNcn2yzfIGIvgwADuM1TN+JnCQ==\"}");
        Assert.Null(m.Verify("6GIhS62XhdG0Pak4tsqlq64SwhuUdqCir90h19Cqk9A="));
    }

    [Fact]
    public void Parses_versions_numerically()
    {
        Assert.True(UpdateManifest.ParseVersion("1.2.10") > UpdateManifest.ParseVersion("1.2.9"));
        Assert.Null(UpdateManifest.ParseVersion("1"));
        Assert.Null(UpdateManifest.ParseVersion("1.x.0"));
    }
}
