using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.BuildingBlocks.Tests;

public sealed class ResultTests
{
    private static readonly Error SampleError = new("Sample.Code", "Sample message");

    [Fact]
    public void Success_has_no_error()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(Error.None, result.Error);
    }

    [Fact]
    public void Failure_keeps_the_error()
    {
        var result = Result.Failure(SampleError);

        Assert.True(result.IsFailure);
        Assert.Equal(SampleError, result.Error);
    }

    [Fact]
    public void Failure_requires_a_real_error()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure(Error.None));
        Assert.Throws<ArgumentException>(() => Result.Failure<int>(Error.None));
    }

    [Fact]
    public void Failure_rejects_null_error()
    {
        Assert.Throws<ArgumentNullException>(() => Result.Failure(null!));
    }

    [Fact]
    public void Value_on_success_returns_value()
    {
        Assert.Equal(42, Result.Success(42).Value);
    }

    [Fact]
    public void Value_on_failure_throws()
    {
        var result = Result.Failure<int>(SampleError);

        Assert.Throws<InvalidOperationException>(() => result.Value);
        Assert.Equal(SampleError, result.Error);
    }
}
