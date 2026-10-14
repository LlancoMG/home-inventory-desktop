using HomeInventory.Application.Common;

namespace HomeInventory.Domain.Tests.Application;

public sealed class CommonResultTests
{
    [Fact]
    public void Success_ReturnsSuccessfulResultWithoutError()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Failure_ReturnsTypedError()
    {
        var error = new Error("Item.NotFound", "No se encontró el artículo.", ErrorType.NotFound);

        var result = Result.Failure(error);

        Assert.True(result.IsFailure);
        Assert.Equal(error, result.Error);
    }

    [Fact]
    public void GenericSuccess_PreservesValue()
    {
        var result = Result<int>.Success(42);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void GenericFailure_HasNoValue()
    {
        var result = Result<string>.Failure(new Error("Validation.Invalid", "Entrada inválida.", ErrorType.Validation));

        Assert.True(result.IsFailure);
        Assert.Null(result.Value);
    }

    [Fact]
    public void CurrentUser_ExposesUserAndHousehold()
    {
        var user_id = Guid.NewGuid();
        var household_id = Guid.NewGuid();

        ICurrentUser current_user = new CurrentUser(user_id, household_id);

        Assert.Equal(user_id, current_user.UserId);
        Assert.Equal(household_id, current_user.HouseholdId);
    }
}
