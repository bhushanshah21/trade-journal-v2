namespace TradeJournal.Application.Authorization;

/// <summary>The request may only be sent by a user in <see cref="Role"/>. Checked by <see cref="AuthorizationBehavior{TRequest,TResponse}"/>.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
public sealed class RequiresRoleAttribute(string role) : Attribute
{
    public string Role { get; } = role;
}

/// <summary>Opt out of the default "must be signed in" rule. Use sparingly.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class AllowAnonymousRequestAttribute : Attribute
{
}
