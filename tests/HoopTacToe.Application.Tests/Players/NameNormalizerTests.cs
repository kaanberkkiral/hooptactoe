using HoopTacToe.Application.Players;

namespace HoopTacToe.Application.Tests.Players;

public class NameNormalizerTests
{
    [Theory]
    [InlineData("LeBron James", "lebron james")]
    [InlineData("Nikola Jokić", "nikola jokic")]
    [InlineData("Hedo Türkoğlu", "hedo turkoglu")]
    [InlineData("Shaquille O'Neal", "shaquille oneal")]
    [InlineData("Karl-Anthony Towns", "karl anthony towns")]
    [InlineData("A.C. Green", "ac green")]
    [InlineData("  Gary   Payton II ", "gary payton ii")]
    [InlineData("Ömer Aşık", "omer asik")]
    [InlineData("Nikola Mirotić", "nikola mirotic")]
    [InlineData("Kristaps Porziņģis", "kristaps porzingis")]
    [InlineData("Jonas Valančiūnas", "jonas valanciunas")]
    [InlineData("Søren Østergaard", "soren ostergaard")]
    public void Normalize_RemovesCaseAccentsAndPunctuation(string name, string expected)
    {
        Assert.Equal(expected, NameNormalizer.Normalize(name));
    }

    [Fact]
    public void Normalize_IsIdempotent()
    {
        var once = NameNormalizer.Normalize("Dražen Petrović");

        Assert.Equal(once, NameNormalizer.Normalize(once));
    }
}
