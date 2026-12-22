using Sniplake.Core.Items;
using Sniplake.Mcp;

namespace Sniplake.Mcp.Tests;

public class SecretCheckTests
{
    [Theory]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----\nMIIEow\n-----END RSA PRIVATE KEY-----")]
    [InlineData("-----BEGIN OPENSSH PRIVATE KEY-----")]
    [InlineData("token je ghp_abcdefghijklmnopqrstuvwxyz0123456789")]
    [InlineData("github_pat_11ABCDEFG0abcdefghijkl_mnopqrstuvwxyz0123456789ABCDEF")]
    [InlineData("AKIAIOSFODNN7EXAMPLE")]
    [InlineData("sk-proj-abcdefghijklmnopqrstuvwxyz123456")]
    [InlineData("xoxb-1234567890-abcdefghij")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U")]
    [InlineData("curl -H 'Authorization: Bearer abcdefghijklmnopqrstuvwxyz0123'")]
    [InlineData("Authorization: Basic dXNlcjpwYXNzd29yZA==")]
    [InlineData("postgres://admin:Tajna123@db01:5432/baza")]
    [InlineData("Server=db01;Database=Narudzbe;User Id=sa;Password=Tajna123!;")]
    [InlineData("Data Source=db01;Initial Catalog=X;Uid=sa;Pwd=abc123xyz;")]
    [InlineData("Server=db01;Database=X;Password=\"Tajna 123\";")]
    [InlineData("DB_PASSWORD=Abc12345")]
    [InlineData("export API_KEY=abc123def456")]
    [InlineData("password: hunter2")]
    [InlineData("  lozinka-token: a1b2c3d4e5\nostalo")]
    [InlineData("client_secret = \"s3cr3t-Value\"")]
    public void Finds_text_that_holds_a_secret(string text)
    {
        var result = SecretCheck.Check(text);

        Assert.NotNull(result);
        Assert.Contains("password manager", result);
    }

    [Theory]
    [InlineData("SELECT password FROM Korisnici WHERE Id = 1")]
    [InlineData("SELECT Ime, COUNT(*) FROM Korisnici GROUP BY Ime HAVING COUNT(*) > 1")]
    [InlineData("SELECT * FROM Korisnici WHERE password IS NULL")]
    [InlineData("ALTER TABLE Korisnici ALTER COLUMN password NVARCHAR(200) NOT NULL")]
    [InlineData("UPDATE Korisnici SET password = @password WHERE Id = @id")]
    [InlineData("UPDATE Korisnici SET password = '{{lozinka}}' WHERE Id = {{id}}")]
    [InlineData("CREATE TABLE T (Id INT, password VARCHAR(50), token VARCHAR(100))")]
    [InlineData("password: varchar(50)")]
    [InlineData("password: required")]
    [InlineData("password: ********")]
    [InlineData("password: {{lozinka}}")]
    [InlineData("token: <your token here>")]
    [InlineData("Password=;")]
    [InlineData("Server=db01;Database=X;User Id=sa;Password={{lozinka}};")]
    [InlineData("Server=db01;Database=X;Integrated Security=true;")]
    [InlineData("-- reset password script for support")]
    [InlineData("Reset the password in Settings, then sign in again.")]
    [InlineData("A task-based, risk-free approach. See https://example.com/docs and ftp://host/file.")]
    [InlineData("https://user@example.com/path")]
    [InlineData("Bearer token goes into the header")]
    [InlineData("Ovo je obična bilješka o izvještajima.")]
    [InlineData("")]
    public void Leaves_ordinary_text_alone(string text) =>
        Assert.Null(SecretCheck.Check(text));

    [Fact]
    public void Nothing_to_check_gives_no_finding()
    {
        Assert.Null(SecretCheck.Check());
        Assert.Null(SecretCheck.Check(null, "", null));
    }

    [Fact]
    public void Several_texts_are_checked_together()
    {
        Assert.Null(SecretCheck.Check("Naslov", "tijelo", "tag"));
        Assert.NotNull(SecretCheck.Check("Naslov", "AKIAIOSFODNN7EXAMPLE"));
    }

    [Fact]
    public void The_answer_never_repeats_the_secret()
    {
        var result = SecretCheck.Check("password: hunter2");

        Assert.DoesNotContain("hunter2", result);
        Assert.DoesNotContain("password: ", result);
    }

    [Fact]
    public void Windows_line_endings_are_handled()
    {
        Assert.NotNull(SecretCheck.Check("opis\r\npassword: hunter2\r\nkraj"));
        Assert.Null(SecretCheck.Check("opis\r\npassword: required\r\nkraj"));
    }
}
