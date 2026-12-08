using AutoFixture;

using StreamScribe.Pointer.Generic;

namespace StreamScribe.Tests.Customizations;

internal sealed class PointerAutoDataCustomization : ICustomization
{
    public void Customize(IFixture fixture)
    {
        // Stop is EXCLUSIVE in v2 (valid positions are Start..Stop).
        // Keep a sane lower bound so Advance()/offset tests don't flake on Stop=0.
        fixture.Register<IInteractivePointer>(() =>
            new InteractivePointer(0, Math.Max(16, fixture.Create<int>() & 0x3FFF)));
    }
}
