using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Households;

/// <summary>
/// Hogar raíz. Su identificador coincide con el hogar que comparten todas las
/// entidades; el límite de cuentas es configurable pero nunca inferior a uno.
/// </summary>
public sealed class Household : Entity
{
    public const int default_max_accounts = 5;
    public const int minimum_max_accounts = 1;
    public const int maximum_max_accounts = 50;

    private Household() : base()
    {
        Name = string.Empty;
        MaxAccounts = default_max_accounts;
    }

    private Household(Guid household_id, string name, int max_accounts)
        : base(household_id, household_id)
    {
        Name = name;
        MaxAccounts = max_accounts;
    }

    public string Name { get; private set; }

    public int MaxAccounts { get; private set; }

    public static DomainResult<Household> Create(
        Guid household_id,
        string name,
        int max_accounts = default_max_accounts)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<Household>.Failure("Household.IdRequired", "El identificador del hogar es obligatorio.");
        }

        var validation = Validate(name, max_accounts);
        if (!validation.IsSuccess)
        {
            return DomainResult<Household>.Failure(validation.Error!.Code, validation.Error.Message);
        }

        return DomainResult<Household>.Success(new Household(
            household_id,
            name.Trim(),
            max_accounts));
    }

    public DomainResult<Household> UpdateSettings(
        string name,
        int max_accounts,
        DateTimeOffset occurred_at_utc)
    {
        var validation = Validate(name, max_accounts);
        if (!validation.IsSuccess)
        {
            return DomainResult<Household>.Failure(validation.Error!.Code, validation.Error.Message);
        }

        Name = name.Trim();
        MaxAccounts = max_accounts;
        MarkUpdated(occurred_at_utc);
        return DomainResult<Household>.Success(this);
    }

    public bool CanAddAccount(int current_account_count) =>
        current_account_count < MaxAccounts;

    private static DomainResult<bool> Validate(string name, int max_accounts)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return DomainResult<bool>.Failure("Household.NameRequired", "El nombre del hogar es obligatorio.");
        }

        if (name.Trim().Length > 200)
        {
            return DomainResult<bool>.Failure("Household.NameTooLong", "El nombre del hogar no puede superar los 200 caracteres.");
        }

        if (max_accounts < minimum_max_accounts || max_accounts > maximum_max_accounts)
        {
            return DomainResult<bool>.Failure(
                "Household.MaxAccountsOutOfRange",
                $"El límite de cuentas debe estar entre {minimum_max_accounts} y {maximum_max_accounts}.");
        }

        return DomainResult<bool>.Success(true);
    }
}
