using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;

namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Provides the timer of LiveSplit through a <c>TimerModel</c> over the state of the timer window.
/// </summary>
/// <remarks>
///     Reaches LiveSplit only through reflection and creates the delegate of every timer call once, so Phase and the calls
///     don't allocate.
/// </remarks>
internal sealed class LiveSplitTimer : IScriptTimer
{
    private const string TimerModelName = "LiveSplit.Model.TimerModel";

    private readonly Func<int> _getPhase;
    private readonly Action _initializeGameTime;
    private readonly Action _pause;
    private readonly Dictionary<int, string> _phases = [];
    private readonly Action _reset;
    private readonly Action _skipSplit;
    private readonly Action _split;
    private readonly Action _start;
    private readonly object _state;
    private readonly PropertyInfo _timingMethod;
    private readonly Action _undoAllPauses;
    private readonly Action _undoSplit;

    /// <summary>
    ///     Initializes a new instance of the <see cref="LiveSplitTimer"/> class.
    /// </summary>
    /// <param name="state">The <c>LiveSplitState</c> of the timer window.</param>
    /// <exception cref="InvalidOperationException">
    ///     LiveSplit doesn't have the members the timer uses.
    /// </exception>
    public LiveSplitTimer(object state)
    {
        _state = state;

        var stateType = state.GetType();
        var modelType = stateType.Assembly.GetType(TimerModelName)
            ?? throw new InvalidOperationException(SR.FormatHostMemberNotFound("LiveSplit.Model", "TimerModel"));
        object model = Activator.CreateInstance(modelType);
        FindProperty(modelType, "CurrentState").SetValue(model, state);

        var phase = FindProperty(stateType, "CurrentPhase");
        foreach (object value in Enum.GetValues(phase.PropertyType))
        {
            _phases[Convert.ToInt32(value, null)] = value.ToString();
        }

        var getPhase = Expression.Convert(Expression.Property(Expression.Constant(state), phase), typeof(int));
        _getPhase = Expression.Lambda<Func<int>>(getPhase).Compile();
        _timingMethod = FindProperty(stateType, "CurrentTimingMethod");

        _initializeGameTime = Bind(model, "InitializeGameTime");
        _pause = Bind(model, "Pause");
        _reset = Bind(model, "Reset");
        _skipSplit = Bind(model, "SkipSplit");
        _split = Bind(model, "Split");
        _start = Bind(model, "Start");
        _undoAllPauses = Bind(model, "UndoAllPauses");
        _undoSplit = Bind(model, "UndoSplit");
    }

    /// <inheritdoc/>
    public string Phase => _phases[_getPhase()];

    /// <inheritdoc/>
    public TimingMethod TimingMethod
    {
        get => (TimingMethod)Enum.Parse(typeof(TimingMethod), _timingMethod.GetValue(_state).ToString());
        set => _timingMethod.SetValue(_state, Enum.Parse(_timingMethod.PropertyType, value.ToString()));
    }

    /// <inheritdoc/>
    public void InitializeGameTime()
    {
        _initializeGameTime();
    }

    /// <inheritdoc/>
    public void Pause()
    {
        _pause();
    }

    /// <inheritdoc/>
    public void Reset()
    {
        _reset();
    }

    /// <inheritdoc/>
    public void SkipSplit()
    {
        _skipSplit();
    }

    /// <inheritdoc/>
    public void Split()
    {
        _split();
    }

    /// <inheritdoc/>
    public void Start()
    {
        _start();
    }

    /// <inheritdoc/>
    public void UndoAllPauses()
    {
        _undoAllPauses();
    }

    /// <inheritdoc/>
    public void UndoSplit()
    {
        _undoSplit();
    }

    // Look up the overload without parameters, because TimerModel also has Reset(bool).
    private static Action Bind(object model, string name)
    {
        var type = model.GetType();
        var method = type.GetMethod(name, Type.EmptyTypes)
            ?? throw new InvalidOperationException(SR.FormatHostMemberNotFound(type.Name, name));

        return (Action)method.CreateDelegate(typeof(Action), model);
    }

    private static PropertyInfo FindProperty(Type type, string name)
    {
        return type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public)
            ?? throw new InvalidOperationException(SR.FormatHostMemberNotFound(type.Name, name));
    }
}
