// ABOUTME: Runs private provenance checks and explicitly opted-in sibling verification.
// ABOUTME: Never writes either repository and returns a failure for invalid or drifting inputs.

using Event.ControlPlane.Boundary;

try
{
    string root = Directory.GetCurrentDirectory();
    string? publicRoot = null;
    bool verifyReference = false;
    for (int index = 0; index < args.Length; index++)
    {
        switch (args[index])
        {
            case "--root" when index + 1 < args.Length:
                root = Path.GetFullPath(args[++index]);
                break;
            case "--public-root" when index + 1 < args.Length:
                publicRoot = Path.GetFullPath(args[++index]);
                break;
            case "--verify-current-reference":
                verifyReference = true;
                break;
            default:
                throw new ArgumentException("Usage: --root PRIVATE_ROOT [--public-root PUBLIC_ROOT [--verify-current-reference]]");
        }
    }

    if (verifyReference && publicRoot is null)
        throw new ArgumentException("--verify-current-reference requires explicit --public-root.");

    BoundaryVerifier.VerifyPrivate(root);
    if (publicRoot is not null)
        await BoundaryVerifier.VerifyPublicAsync(root, publicRoot, verifyReference);
    Console.WriteLine(publicRoot is null
        ? "Private boundary and provenance verified. Sibling repository was not inspected."
        : "Public/private boundary verified; sibling HEAD and literal status remained unchanged.");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}
