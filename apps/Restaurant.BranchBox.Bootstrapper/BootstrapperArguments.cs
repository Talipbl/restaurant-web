namespace Restaurant.BranchBox.Bootstrapper;

internal static class BootstrapperArguments
{
    public static string GetRequiredValue(string[] args, string name)
    {
        for (var index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], name, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(args[index + 1]))
            {
                return args[index + 1];
            }
        }

        throw new ArgumentException($"{name} zorunludur.");
    }
}
