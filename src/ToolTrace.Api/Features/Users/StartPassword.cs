using System.Security.Cryptography;

namespace ToolTrace.Api.Features.Users;

/// <summary>
/// A random start password such as <c>Kd7m-Rw4t-Hp9x</c>. The server makes it, so an account never starts with
/// "Welcome1!": about 69 bits, short enough to read out, and without characters that look alike (0 and O, 1, l and I).
/// </summary>
public static class StartPassword
{
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";
    private const int Length = 12;

    public static string Create()
    {
        // One of each kind first, because the password policy asks for them; the dashes are its symbol.
        Span<char> characters = stackalloc char[Length];
        RandomNumberGenerator.GetItems(Upper, characters[..1]);
        RandomNumberGenerator.GetItems(Lower, characters[1..2]);
        RandomNumberGenerator.GetItems(Digits, characters[2..3]);
        RandomNumberGenerator.GetItems(Upper + Lower + Digits, characters[3..]);
        RandomNumberGenerator.Shuffle(characters);

        return $"{characters[..4]}-{characters[4..8]}-{characters[8..]}";
    }
}
