using FluentAssertions;
using System;

namespace Hector.Data.Tests;

public class AsyncDaoFactoryTests
{
    [Fact]
    public void CreateAsyncDao_UnknownProvider_ThrowsTypeLoadException()
    {
        Action act = () => AsyncDaoFactory.CreateAsyncDao("Unknown", "cs", "dbo");

        act.Should().Throw<TypeLoadException>();
    }
}
