using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Common;

/// <summary>Validates an options class with its own rule method and reports every broken rule at start-up.</summary>
internal sealed class RulesValidator<TOptions>(Func<TOptions, IEnumerable<string>> rules) : IValidateOptions<TOptions>
    where TOptions : class
{
    public ValidateOptionsResult Validate(string? name, TOptions options)
    {
        var errors = rules(options).ToList();
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
