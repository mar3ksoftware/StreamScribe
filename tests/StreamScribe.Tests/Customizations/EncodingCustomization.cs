using AutoFixture;

using System.Text;

namespace StreamScribe.Tests.Customizations;

internal sealed class EncodingCustomization : ICustomization
{
    private static readonly Encoding[] Encodings =
        new[] { Encoding.ASCII, Encoding.UTF8, Encoding.Unicode, Encoding.UTF32 };

    public void Customize(IFixture fixture)
    {
        // System.Text.Encoding is abstract — AutoFixture cannot create it by
        // default, so every theory taking an Encoding errors out. Provide a
        // rotation of real encodings instead (v1 suite was red here).
        fixture.Register<Encoding>(() => Encodings[Math.Abs(fixture.Create<int>() % Encodings.Length)]);
    }
}
