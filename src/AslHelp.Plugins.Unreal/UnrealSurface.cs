using AslHelp.Engines.Profiles;
using AslHelp.Engines.Unreal;
using AslHelp.Plugins.Members;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace AslHelp.Plugins.Unreal;

/// <summary>
///     Provides the roots and the loaded packages of the game to a script, which chains and lookups start at.
/// </summary>
/// <remarks>
///     The surface belongs to 1 game process, so a script gets it again from <c>vars.Helper.Unreal</c> in <c>init {}</c>.
///     A failed lookup throws an <see cref="InvalidOperationException"/> with the reason of the engine library.
/// </remarks>
public sealed class UnrealSurface
{
    private const string GetJustification = "The lookups of every engine plugin are Get methods, like GetPackage.";

    private readonly ProfileSelection<UnrealProfile> _selection;
    private readonly UnrealGame _unrealGame;

    /// <summary>
    ///     Initializes a new instance of the <see cref="UnrealSurface"/> class.
    /// </summary>
    /// <param name="unrealGame">The game, attached with a catalog.</param>
    internal UnrealSurface(UnrealGame unrealGame)
    {
        _unrealGame = unrealGame;

        // Take the pick of the game, because an attach with a catalog always sets it.
        _selection = unrealGame.Selection!;
    }

    /// <summary>
    ///     Gets the engine version of the game, like <c>4.19.2</c>, which the plugin read from the executable or took from <c>unreal.version</c>.
    /// </summary>
    public string EngineVersion => _selection.Target.Version.Text;

    /// <summary>
    ///     Gets the profile document that the plugin picked, like <c>Profiles/unreal4-4.18.3-win-x64-shipping.json</c> for a shipped
    ///     document or the full path of a file of <c>unreal.profiles</c>.
    /// </summary>
    /// <remarks>
    ///     The plugin only adds shipped documents and files, which both have a source.
    /// </remarks>
    public string ProfileName => _selection.Entry.Source!;

    /// <summary>
    ///     Gets the chain that starts at the <c>GEngine</c> global, like <c>GetGEngine().GameViewport.World</c>.
    /// </summary>
    /// <returns>
    ///     The chain.
    /// </returns>
    [SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = GetJustification)]
    public MemberChain GetGEngine()
    {
        return new MemberChain(_unrealGame.GEngine.Path);
    }

    /// <summary>
    ///     Gets the chain that starts at the <c>GWorld</c> global, like <c>GetGWorld().AuthorityGameMode</c>.
    /// </summary>
    /// <remarks>
    ///     On Unreal Engine 3 the class <c>World</c> doesn't have any reflected properties, so start at <see cref="GetGEngine"/>
    ///     or at an instance of a class there.
    /// </remarks>
    /// <returns>
    ///     The chain.
    /// </returns>
    [SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = GetJustification)]
    public MemberChain GetGWorld()
    {
        return new MemberChain(_unrealGame.GWorld.Path);
    }

    /// <summary>
    ///     Finds the loaded package called <paramref name="name"/>, ignoring case.
    /// </summary>
    /// <param name="name">The name of the package, like <c>/Script/Engine</c> or <c>Engine</c> on Unreal Engine 3.</param>
    /// <returns>
    ///     The package.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     No loaded package has the name or the search doesn't read.
    /// </exception>
    public UnrealPackageSurface GetPackage(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return new UnrealPackageSurface(Unwrap(_unrealGame.FindPackage(name)));
    }

    /// <summary>
    ///     Lists the loaded packages.
    /// </summary>
    /// <returns>
    ///     The packages in the order of the object array.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The object array doesn't read.
    /// </exception>
    [SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = GetJustification)]
    public UnrealPackageSurface[] GetPackages()
    {
        return [.. Unwrap(_unrealGame.GetPackages()).Select(static package => new UnrealPackageSurface(package))];
    }

    /// <summary>
    ///     Gets the chain that starts at the 1st live object of the class called <paramref name="name"/>, like a game instance subsystem.
    /// </summary>
    /// <remarks>
    ///     Each read finds the object again while it's missing, so a subsystem that the game creates later shows up.
    /// </remarks>
    /// <param name="name">The name of the class without a prefix, like <c>MySubsystem</c>.</param>
    /// <returns>
    ///     The chain.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The profile doesn't have subsystems, like a profile before 4.22.
    /// </exception>
    public MemberChain GetSubsystem(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return new MemberChain(Unwrap(_unrealGame.FindSubsystem(name)).Path);
    }

    /// <summary>
    ///     Returns the value of a lookup of the engine library or throws its reason.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="result">The result of the lookup.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The lookup failed.
    /// </exception>
    internal static T Unwrap<T>(Result<T> result)
    {
        return result.TryUnwrap(out var value, out var error) ? value : throw new InvalidOperationException(error.Message);
    }
}
