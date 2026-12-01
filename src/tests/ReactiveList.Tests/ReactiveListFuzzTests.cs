// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace ReactiveList.Tests;

/// <summary>CsCheck model-based fuzz tests that compare <see cref="ReactiveList{T}"/> with <see cref="List{T}"/> and replay its notifications.</summary>
public class ReactiveListFuzzTests
{
    /// <summary>The largest item value produced by the generators; a small range keeps duplicates frequent.</summary>
    private const int MaxValue = 6;

    /// <summary>The largest index produced by the generators; it exceeds the list size so invalid indexes occur.</summary>
    private const int MaxIndex = 12;

    /// <summary>The largest generated array length.</summary>
    private const int MaxArrayLength = 6;

    /// <summary>The largest divisor used by the removal predicate.</summary>
    private const int MaxDivisor = 3;

    /// <summary>The largest number of repeated disposals.</summary>
    private const int MaxDisposals = 4;

    /// <summary>The number of random sequences checked by each test.</summary>
    private const int Iterations = 250;

    /// <summary>The number of worker threads used by CsCheck; one keeps the sequences deterministic per seed.</summary>
    private const int Threads = 1;

    /// <summary>The number of distinct edit script steps.</summary>
    private const int EditStepCount = 8;

    /// <summary>The generator for item values.</summary>
    private static readonly Gen<int> Value = Gen.Int[0, MaxValue];

    /// <summary>The generator for possibly invalid indexes.</summary>
    private static readonly Gen<int> Index = Gen.Int[-1, MaxIndex];

    /// <summary>The generator for small item arrays.</summary>
    private static readonly Gen<int[]> Values = Value.Array[0, MaxArrayLength];

    /// <summary>The generator for scripts executed inside <see cref="ReactiveList{T}.Edit"/>.</summary>
    private static readonly Gen<EditStep[]> EditScript =
        Gen.Select(Gen.Int[0, EditStepCount - 1], Value, Value, static (kind, a, b) => new EditStep(kind, a, b)).Array[0, MaxArrayLength];

    /// <summary>The edit step implementations indexed by <see cref="EditStep.Kind"/>.</summary>
    private static readonly Action<IEditableList<int>, int, int>[] EditActions =
    [
        static (list, a, _) => list.Add(a),
        static (list, a, b) => list.Insert(a % (list.Count + 1), b),
        static (list, a, _) =>
        {
            if (list.Count > 0)
            {
                list.RemoveAt(a % list.Count);
            }
        },
        static (list, a, ignored) =>
        {
            _ = list.Remove(a);
        },
        static (list, a, _) =>
        {
            if (a < MaxDivisor)
            {
                list.Clear();
            }
        },
        static (list, a, b) =>
        {
            if (list.Count > 0)
            {
                list.Move(a % list.Count, b % list.Count);
            }
        },
        static (list, a, b) => list.AddRange([a, b]),
        static (list, a, b) =>
        {
            if (list.Count > 0)
            {
                list[a % list.Count] = b;
            }
        },
    ];

    /// <summary>Applies every public mutation to a list and to <see cref="List{T}"/> and checks contents, history and notifications.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task ModelBased_AllMutations_WithObservers_MatchListModel()
    {
        CreateInitial(observe: true).SampleModelBased(
            CreateOperations(),
            equal: static (subject, model) => subject.Matches(model),
            iter: Iterations,
            threads: Threads,
            printActual: static subject => subject.Describe(),
            printModel: static model => model.Describe());
        return Task.CompletedTask;
    }

    /// <summary>Runs the same sequences without any observers so the zero-observer fast path and lazy mirrors are checked.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task ModelBased_AllMutations_WithoutObservers_MatchListModel()
    {
        CreateInitial(observe: false).SampleModelBased(
            CreateOperations(),
            equal: static (subject, model) => subject.Matches(model),
            iter: Iterations,
            threads: Threads,
            printActual: static subject => subject.Describe(),
            printModel: static model => model.Describe());
        return Task.CompletedTask;
    }

    /// <summary>Checks that disposing repeatedly completes the stream once, keeps reads working and makes mutations fail.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task Dispose_Repeated_IsIdempotentAndKeepsReadsWorking()
    {
        Gen.Select(Values, Gen.Int[1, MaxDisposals]).Sample(static input => IsDisposeContractMet(input.Item1, input.Item2), iter: Iterations, threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks that enumeration, copying, spans, memory and the indexer all agree with <see cref="ReactiveList{T}.ToArray"/>.</summary>
    /// <returns>A completed task.</returns>
    [Test]
    public Task ReadApis_AgreeWithEachOther()
    {
        Values.Sample(AreReadsConsistent, iter: Iterations, threads: Threads);
        return Task.CompletedTask;
    }

    /// <summary>Checks the dispose contract for one list.</summary>
    /// <param name="values">The initial items.</param>
    /// <param name="disposals">The number of times to dispose.</param>
    /// <returns><see langword="true"/> when the contract holds.</returns>
    private static bool IsDisposeContractMet(int[] values, int disposals)
    {
        var list = new ReactiveList<int>(values);
        var completions = 0;
        using var subscription = list.Stream.Subscribe(static _ => { }, static _ => { }, () => completions++);

        for (var i = 0; i < disposals; i++)
        {
            list.Dispose();
        }

        return list.IsDisposed
            && completions == 1
            && list.ToArray().AsSpan().SequenceEqual(values)
            && ThrowsObjectDisposed(list);
    }

    /// <summary>Tests whether adding to a disposed list throws <see cref="ObjectDisposedException"/>.</summary>
    /// <param name="list">The disposed list.</param>
    /// <returns><see langword="true"/> when it throws.</returns>
    private static bool ThrowsObjectDisposed(ReactiveList<int> list)
    {
        try
        {
            list.Add(1);
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    /// <summary>Checks that every read API of a list agrees.</summary>
    /// <param name="values">The items.</param>
    /// <returns><see langword="true"/> when the reads agree.</returns>
    private static bool AreReadsConsistent(int[] values)
    {
        using var list = new ReactiveList<int>(values);
        var copied = new int[values.Length];
        list.CopyTo(copied, 0);
        var indexed = new int[values.Length];
        for (var i = 0; i < indexed.Length; i++)
        {
            indexed[i] = list[i];
        }

        return list.Count == values.Length
            && new List<int>(list).SequenceEqual(values)
            && copied.SequenceEqual(values)
            && indexed.SequenceEqual(values)
            && list.AsSpan().SequenceEqual(values)
            && list.AsMemory().Span.SequenceEqual(values)
            && list.ToArray().SequenceEqual(values);
    }

    /// <summary>Creates the generator for the initial subject and model pair.</summary>
    /// <param name="observe">Whether the subject subscribes to its own change notifications.</param>
    /// <returns>The initial pair generator.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Gen<(Subject Actual, Model Expected)> CreateInitial(bool observe) =>
        Gen.Select(Values, Gen.Bool, static (values, touch) => (values, touch))
            .Select(pair =>
            {
                var subject = new Subject(pair.values, observe);
                var model = new Model(pair.values);
                if (pair.touch)
                {
                    subject.TouchAll();
                    model.TouchAll();
                }

                return (subject, model);
            });

    /// <summary>Creates every operation generator.</summary>
    /// <returns>The operation generators.</returns>
    private static GenOperation<Subject, Model>[] CreateOperations() => [.. CreateItemOperations(), .. CreateBulkOperations()];

    /// <summary>Creates the operation generators that act on single items or indexes.</summary>
    /// <returns>The operation generators.</returns>
    private static GenOperation<Subject, Model>[] CreateItemOperations() =>
    [
        Value.Operation<Subject, Model>(
            static v => $"Add({v})",
            static (s, v) => s.Run(() => s.List.Add(v)),
            static (m, v) => m.Run(() => m.Add(v))),
        Gen.Select(Index, Value).Operation<Subject, Model>(
            static t => $"Insert({t.Item1}, {t.Item2})",
            static (s, t) => s.Run(() => s.List.Insert(t.Item1, t.Item2)),
            static (m, t) => m.Run(() => m.Insert(t.Item1, t.Item2))),
        Value.Operation<Subject, Model>(
            static v => $"Remove({v})",
            static (s, v) => s.Run(() => s.List.Remove(v).ToString()),
            static (m, v) => m.Run(() => m.Remove(v).ToString())),
        Index.Operation<Subject, Model>(
            static i => $"RemoveAt({i})",
            static (s, i) => s.Run(() => s.List.RemoveAt(i)),
            static (m, i) => m.Run(() => m.RemoveAt(i))),
        Gen.Select(Value, Value).Operation<Subject, Model>(
            static t => $"Update({t.Item1}, {t.Item2})",
            static (s, t) => s.Run(() => s.List.Update(t.Item1, t.Item2)),
            static (m, t) => m.Run(() => m.Update(t.Item1, t.Item2))),
        Gen.Select(Index, Value).Operation<Subject, Model>(
            static t => $"this[{t.Item1}] = {t.Item2}",
            static (s, t) => s.Run(() => SetIndexer(s.List, t.Item1, t.Item2)),
            static (m, t) => m.Run(() => m.SetItem(t.Item1, t.Item2))),
        Gen.Select(Index, Index).Operation<Subject, Model>(
            static t => $"Move({t.Item1}, {t.Item2})",
            static (s, t) => s.Run(() => s.List.Move(t.Item1, t.Item2)),
            static (m, t) => m.Run(() => m.Move(t.Item1, t.Item2))),
        Value.Operation<Subject, Model>(
            static v => $"IList.Add({v})",
            static (s, v) => s.Run(() => ((IList)s.List).Add(v).ToString()),
            static (m, v) => m.Run(() => m.NonGenericAdd(v).ToString())),
        Gen.Select(Index, Value).Operation<Subject, Model>(
            static t => $"IList.Insert({t.Item1}, {t.Item2})",
            static (s, t) => s.Run(() => ((IList)s.List).Insert(t.Item1, t.Item2)),
            static (m, t) => m.Run(() => m.Insert(t.Item1, t.Item2))),
        Gen.Operation<Subject, Model>(
            "TouchAll()",
            static s => s.TouchAll(),
            static m => m.TouchAll()),
    ];

    /// <summary>Creates the operation generators that act on ranges, predicates, whole-list changes or edit scripts.</summary>
    /// <returns>The operation generators.</returns>
    private static GenOperation<Subject, Model>[] CreateBulkOperations() =>
    [
        Values.Operation<Subject, Model>(
            static a => $"AddRange([{string.Join(",", a)}])",
            static (s, a) => s.Run(() => s.List.AddRange(a)),
            static (m, a) => m.Run(() => m.AddRange(a))),
        Values.Operation<Subject, Model>(
            static a => $"AddRange(span [{string.Join(",", a)}])",
            static (s, a) => s.Run(() => s.List.AddRange(a.AsSpan())),
            static (m, a) => m.Run(() => m.AddRange(a))),
        Gen.Select(Index, Values).Operation<Subject, Model>(
            static t => $"InsertRange({t.Item1}, [{string.Join(",", t.Item2)}])",
            static (s, t) => s.Run(() => s.List.InsertRange(t.Item1, t.Item2)),
            static (m, t) => m.Run(() => m.InsertRange(t.Item1, t.Item2))),
        Gen.Select(Index, Index).Operation<Subject, Model>(
            static t => $"RemoveRange({t.Item1}, {t.Item2})",
            static (s, t) => s.Run(() => s.List.RemoveRange(t.Item1, t.Item2)),
            static (m, t) => m.Run(() => m.RemoveRange(t.Item1, t.Item2))),
        Values.Operation<Subject, Model>(
            static a => $"Remove([{string.Join(",", a)}])",
            static (s, a) => s.Run(() => s.List.Remove(a)),
            static (m, a) => m.Run(() => m.RemoveEnumerable(a))),
        Gen.Int[1, MaxDivisor].Operation<Subject, Model>(
            static k => $"RemoveMany(v % {k} == 0)",
            static (s, k) => s.Run(() => s.List.RemoveMany(v => v % k == 0).ToString()),
            static (m, k) => m.Run(() => m.RemoveMany(k).ToString())),
        Gen.Operation<Subject, Model>(
            "Clear()",
            static s => s.Run(() => s.List.Clear()),
            static m => m.Run(m.Clear)),
        Gen.Bool.Operation<Subject, Model>(
            static notify => $"ClearWithoutDeallocation({notify})",
            static (s, notify) => s.RunSilentClear(notify),
            static (m, notify) => m.Run(() => m.ClearWithoutDeallocation(notify))),
        Values.Operation<Subject, Model>(
            static a => $"ReplaceAll([{string.Join(",", a)}])",
            static (s, a) => s.Run(() => s.List.ReplaceAll(a)),
            static (m, a) => m.Run(() => m.ReplaceAll(a))),
        EditScript.Operation<Subject, Model>(
            static script => $"Edit({script.Length} steps)",
            static (s, script) => s.RunEdit(script),
            static (m, script) => m.RunEdit(script)),
    ];

    /// <summary>Assigns through the indexer.</summary>
    /// <param name="list">The list.</param>
    /// <param name="index">The index.</param>
    /// <param name="value">The value.</param>
    private static void SetIndexer(ReactiveList<int> list, int index, int value) => list[index] = value;

    /// <summary>Maps an exception onto a comparable outcome label; every argument error is treated alike.</summary>
    /// <param name="action">The action to run.</param>
    /// <returns>The outcome label.</returns>
    private static string Execute(Func<object?> action)
    {
        try
        {
            var result = action();
            return result is null ? "ok" : $"ok:{result}";
        }
        catch (ArgumentException)
        {
            return "argument";
        }
        catch (ObjectDisposedException)
        {
            return "disposed";
        }
    }

    /// <summary>Applies an edit script to an editable list.</summary>
    /// <param name="list">The editable list.</param>
    /// <param name="script">The script steps.</param>
    private static void ApplyScript(IEditableList<int> list, EditStep[] script)
    {
        foreach (var step in script)
        {
            EditActions[step.Kind](list, step.A, step.B);
        }
    }

    /// <summary>One step of an edit script.</summary>
    /// <param name="Kind">The index of the action to run.</param>
    /// <param name="A">The first argument.</param>
    /// <param name="B">The second argument.</param>
    private readonly record struct EditStep(int Kind, int A, int B);

    /// <summary>Wraps the list under test and every observation made of it.</summary>
    private sealed class Subject
    {
        /// <summary>The collection-changed replay of the list.</summary>
        private readonly List<int> _collectionShadow;

        /// <summary>The stream replay of the list.</summary>
        private readonly List<int> _streamShadow;

        /// <summary>The collection-changed replay of the <see cref="ReactiveList{T}.Items"/> mirror.</summary>
        private readonly List<int> _itemsShadow = [];

        /// <summary>Whether the list's own notifications are observed.</summary>
        private readonly bool _observe;

        /// <summary>The materialised items mirror, if touched.</summary>
        private ReadOnlyObservableCollection<int>? _items;

        /// <summary>The materialised added history, if touched.</summary>
        private ReadOnlyObservableCollection<int>? _added;

        /// <summary>The materialised removed history, if touched.</summary>
        private ReadOnlyObservableCollection<int>? _removed;

        /// <summary>The materialised changed history, if touched.</summary>
        private ReadOnlyObservableCollection<int>? _changed;

        /// <summary>The latest snapshot received from <see cref="ReactiveList{T}.CurrentItems"/>.</summary>
        private int[]? _current;

        /// <summary>The first contract violation found while running operations.</summary>
        private string? _violation;

        /// <summary>Initializes a new instance of the <see cref="Subject"/> class.</summary>
        /// <param name="values">The initial items.</param>
        /// <param name="observe">Whether to observe the list's notifications.</param>
        public Subject(int[] values, bool observe)
        {
            List = new(values);
            _observe = observe;
            _collectionShadow = [.. values];
            _streamShadow = [.. values];
            Outcome = "ok";
            if (!observe)
            {
                return;
            }

            List.CollectionChanged += (_, args) => Replay(_collectionShadow, args, List.ToArray);
            _ = List.Stream.Subscribe(OnStream);
        }

        /// <summary>Gets the list under test.</summary>
        public ReactiveList<int> List { get; }

        /// <summary>Gets the outcome label of the last operation.</summary>
        public string Outcome { get; private set; }

        /// <summary>Runs an operation, recording its outcome and checking version behaviour.</summary>
        /// <param name="action">The operation.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Run(Action action) => Run(() =>
        {
            action();
            return null;
        });

        /// <summary>Runs an operation that returns a value, recording its outcome and checking version behaviour.</summary>
        /// <param name="action">The operation.</param>
        public void Run(Func<object?> action)
        {
            var before = List.ToArray();
            var versionBefore = List.Version;
            Outcome = Execute(action);
            var after = List.ToArray();
            var versionAfter = List.Version;
            if (versionAfter < versionBefore)
            {
                _violation = "version went backwards";
            }
            else if (versionAfter == versionBefore && !before.AsSpan().SequenceEqual(after))
            {
                _violation = "contents changed without a version change";
            }
        }

        /// <summary>Runs <see cref="ReactiveList{T}.ClearWithoutDeallocation(bool)"/>.</summary>
        /// <param name="notify">Whether observers are told.</param>
        public void RunSilentClear(bool notify)
        {
            Run(() => List.ClearWithoutDeallocation(notify));
            if (notify)
            {
                return;
            }

            // A silent clear tells only the Items mirror, so the other replays are re-based on the real contents.
            _collectionShadow.Clear();
            _streamShadow.Clear();
        }

        /// <summary>Runs an edit script through <see cref="ReactiveList{T}.Edit"/>.</summary>
        /// <param name="script">The script.</param>
        public void RunEdit(EditStep[] script)
        {
            Run(() => List.Edit(wrapper => ApplyScript(wrapper, script)));
            var expected = List.ToArray();

            // Edit reports membership only, so the position-based replay is re-based after checking the multiset.
            if (_observe && !_streamShadow.Order().SequenceEqual(expected.Order()))
            {
                _violation = "stream replay disagrees with the list after Edit";
            }

            _streamShadow.Clear();
            _streamShadow.AddRange(expected);
        }

        /// <summary>Materialises every lazily created observable view of the list.</summary>
        public void TouchAll()
        {
            if (_items is null)
            {
                var mirror = List.Items;
                _items = mirror;
                _itemsShadow.Clear();
                _itemsShadow.AddRange(mirror);
                ((INotifyCollectionChanged)mirror).CollectionChanged += (_, args) => Replay(_itemsShadow, args, () => [.. mirror]);
            }

            _added ??= List.ItemsAdded;
            _removed ??= List.ItemsRemoved;
            _changed ??= List.ItemsChanged;
            if (_current is not null)
            {
                return;
            }

            _current = [];
            _ = List.CurrentItems.Subscribe(items => _current = [.. items]);
        }

        /// <summary>Checks this subject against the model.</summary>
        /// <param name="model">The model.</param>
        /// <returns><see langword="true"/> when they agree.</returns>
        public bool Matches(Model model)
        {
            _violation ??= CheckContents(model)
                ?? CheckReplays()
                ?? CheckMirror()
                ?? CheckHistory(model)
                ?? CheckCurrent(model);
            return _violation is null;
        }

        /// <summary>Describes the subject for failure output.</summary>
        /// <returns>The description.</returns>
        public string Describe() =>
            $"items [{string.Join(",", List.ToArray())}] outcome {Outcome} collection [{string.Join(",", _collectionShadow)}] stream [{string.Join(",", _streamShadow)}] violation {_violation}";

        /// <summary>Compares two item collections, optionally ignoring order.</summary>
        /// <param name="actual">The actual items.</param>
        /// <param name="expected">The expected items.</param>
        /// <param name="ignoreOrder">Whether only the multiset must match.</param>
        /// <returns><see langword="true"/> when they match.</returns>
        private static bool SameItems(IEnumerable<int> actual, IEnumerable<int> expected, bool ignoreOrder) =>
            ignoreOrder ? actual.Order().SequenceEqual(expected.Order()) : actual.SequenceEqual(expected);

        /// <summary>Replays a collection-changed notification onto a shadow list.</summary>
        /// <param name="shadow">The shadow list.</param>
        /// <param name="args">The notification arguments.</param>
        /// <param name="resync">Reads the authoritative contents for a reset.</param>
        private static void Replay(List<int> shadow, NotifyCollectionChangedEventArgs args, Func<int[]> resync)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Add:
                {
                    shadow.Insert(args.NewStartingIndex, (int)args.NewItems![0]!);
                    break;
                }

                case NotifyCollectionChangedAction.Remove:
                {
                    shadow.RemoveAt(args.OldStartingIndex);
                    break;
                }

                case NotifyCollectionChangedAction.Replace:
                {
                    shadow[args.NewStartingIndex] = (int)args.NewItems![0]!;
                    break;
                }

                case NotifyCollectionChangedAction.Move:
                {
                    var moved = shadow[args.OldStartingIndex];
                    shadow.RemoveAt(args.OldStartingIndex);
                    shadow.Insert(args.NewStartingIndex, moved);
                    break;
                }

                default:
                {
                    shadow.Clear();
                    shadow.AddRange(resync());
                    break;
                }
            }
        }

        /// <summary>Compares the contents, count and indexer with the model.</summary>
        /// <param name="model">The model.</param>
        /// <returns>A description of the disagreement, or <see langword="null"/>.</returns>
        private string? CheckContents(Model model)
        {
            if (Outcome != model.Outcome)
            {
                return $"outcome {Outcome} vs {model.Outcome}";
            }

            var items = List.ToArray();
            if (!items.AsSpan().SequenceEqual(model.Items.ToArray()) || List.Count != model.Items.Count)
            {
                return "contents";
            }

            for (var i = 0; i < items.Length; i++)
            {
                if (List[i] != items[i])
                {
                    return "indexer";
                }
            }

            return null;
        }

        /// <summary>Compares the notification replays with the list.</summary>
        /// <returns>A description of the disagreement, or <see langword="null"/>.</returns>
        private string? CheckReplays()
        {
            var items = List.ToArray();
            return _observe && !(_collectionShadow.SequenceEqual(items) && _streamShadow.SequenceEqual(items))
                ? $"notification replay: collection [{string.Join(",", _collectionShadow)}] stream [{string.Join(",", _streamShadow)}]"
                : null;
        }

        /// <summary>Compares the <see cref="ReactiveList{T}.Items"/> mirror and its replay with the list.</summary>
        /// <returns>A description of the disagreement, or <see langword="null"/>.</returns>
        private string? CheckMirror()
        {
            var items = List.ToArray();
            return _items is not null && !(_items.SequenceEqual(items) && _itemsShadow.SequenceEqual(items))
                ? $"Items mirror [{string.Join(",", _items)}] replay [{string.Join(",", _itemsShadow)}]"
                : null;
        }

        /// <summary>Compares the added, removed and changed history collections with the model.</summary>
        /// <param name="model">The model.</param>
        /// <returns>A description of the disagreement, or <see langword="null"/>.</returns>
        private string? CheckHistory(Model model)
        {
            if (_added is not null && !SameItems(_added, model.Added, model.HistoryOrderIsLoose))
            {
                return $"ItemsAdded [{string.Join(",", _added)}] vs [{string.Join(",", model.Added)}]";
            }

            if (_removed is not null && !SameItems(_removed, model.Removed, model.HistoryOrderIsLoose))
            {
                return $"ItemsRemoved [{string.Join(",", _removed)}] vs [{string.Join(",", model.Removed)}]";
            }

            return _changed is not null && !SameItems(_changed, model.Changed, model.HistoryOrderIsLoose)
                ? $"ItemsChanged [{string.Join(",", _changed)}] vs [{string.Join(",", model.Changed)}]"
                : null;
        }

        /// <summary>Compares the latest current-items snapshot with the model.</summary>
        /// <param name="model">The model.</param>
        /// <returns>A description of the disagreement, or <see langword="null"/>.</returns>
        private string? CheckCurrent(Model model) =>
            _current is not null && !model.CurrentIsIndeterminate && !_current.SequenceEqual(model.CurrentExpected)
                ? $"CurrentItems [{string.Join(",", _current)}] vs [{string.Join(",", model.CurrentExpected)}]"
                : null;

        /// <summary>Replays a stream notification onto the stream shadow.</summary>
        /// <param name="notification">The notification.</param>
        private void OnStream(CacheNotify<int> notification)
        {
            if (notification.Batch is null)
            {
                OnSingleItem(notification);
                return;
            }

            OnBatch(notification, notification.Batch);
            notification.Batch.Dispose();
        }

        /// <summary>Replays a single-item or clear notification.</summary>
        /// <param name="notification">The notification.</param>
        private void OnSingleItem(CacheNotify<int> notification)
        {
            switch (notification.Action)
            {
                case CacheAction.Added:
                {
                    _streamShadow.Insert(notification.CurrentIndex, notification.Item);
                    break;
                }

                case CacheAction.Removed:
                {
                    _streamShadow.RemoveAt(notification.CurrentIndex);
                    break;
                }

                case CacheAction.Updated:
                {
                    _streamShadow[notification.CurrentIndex] = notification.Item;
                    break;
                }

                case CacheAction.Moved:
                {
                    _streamShadow.RemoveAt(notification.PreviousIndex);
                    _streamShadow.Insert(notification.CurrentIndex, notification.Item);
                    break;
                }

                case CacheAction.Cleared:
                {
                    _streamShadow.Clear();
                    break;
                }

                default:
                {
                    // Refresh and batch-only actions do not change positions.
                    break;
                }
            }
        }

        /// <summary>Replays a batch notification.</summary>
        /// <param name="notification">The notification.</param>
        /// <param name="batch">The batch.</param>
        private void OnBatch(CacheNotify<int> notification, PooledBatch<int> batch)
        {
            var items = new ArraySegment<int>(batch.Items, 0, batch.Count);
            switch (notification.Action)
            {
                case CacheAction.BatchAdded:
                {
                    _streamShadow.InsertRange(notification.CurrentIndex >= 0 ? notification.CurrentIndex : _streamShadow.Count, items);
                    break;
                }

                case CacheAction.BatchRemoved:
                {
                    RemoveBatch(notification.CurrentIndex, items);
                    break;
                }

                case CacheAction.Cleared:
                {
                    _streamShadow.Clear();
                    break;
                }

                default:
                {
                    // Other batch actions do not change positions.
                    break;
                }
            }
        }

        /// <summary>Removes a batch either by position or by value.</summary>
        /// <param name="index">The start position, or a negative value when unknown.</param>
        /// <param name="items">The removed items.</param>
        private void RemoveBatch(int index, ArraySegment<int> items)
        {
            if (index >= 0)
            {
                _streamShadow.RemoveRange(index, items.Count);
                return;
            }

            foreach (var item in items)
            {
                _ = _streamShadow.Remove(item);
            }
        }
    }

    /// <summary>The reference implementation built on <see cref="List{T}"/>.</summary>
    private sealed class Model
    {
        /// <summary>Whether the last operation was a silent clear that raises no notification.</summary>
        private bool _silent;

        /// <summary>Whether a silent clear left the current-items observable showing an older snapshot.</summary>
        private bool _unsynced;

        /// <summary>Whether the current-items observable has been subscribed.</summary>
        private int _currentTouched;

        /// <summary>Initializes a new instance of the <see cref="Model"/> class.</summary>
        /// <param name="values">The initial items.</param>
        public Model(int[] values)
        {
            Items = [.. values];
            Added = [];
            Removed = [];
            Changed = [];
            CurrentExpected = [];
            Outcome = "ok";
        }

        /// <summary>Gets the model contents.</summary>
        public List<int> Items { get; }

        /// <summary>Gets the items expected in <see cref="ReactiveList{T}.ItemsAdded"/>.</summary>
        public List<int> Added { get; private set; }

        /// <summary>Gets the items expected in <see cref="ReactiveList{T}.ItemsRemoved"/>.</summary>
        public List<int> Removed { get; private set; }

        /// <summary>Gets the items expected in <see cref="ReactiveList{T}.ItemsChanged"/>.</summary>
        public List<int> Changed { get; private set; }

        /// <summary>Gets the snapshot the current-items observable should have delivered last.</summary>
        public List<int> CurrentExpected { get; private set; }

        /// <summary>Gets the outcome label of the last operation.</summary>
        public string Outcome { get; private set; }

        /// <summary>Gets a value indicating whether the added and removed history came from an edit, where only the multiset is specified.</summary>
        public bool HistoryOrderIsLoose { get; private set; }

        /// <summary>Gets a value indicating whether a silent clear makes the current-items snapshot depend on unspecified no-op behaviour.</summary>
        public bool CurrentIsIndeterminate => _unsynced;

        /// <summary>Runs an operation, recording the outcome.</summary>
        /// <param name="action">The operation.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Run(Action action) => Run(() =>
        {
            action();
            return null;
        });

        /// <summary>Runs an operation that returns a value, recording the outcome.</summary>
        /// <param name="action">The operation.</param>
        public void Run(Func<object?> action)
        {
            _silent = false;
            var before = Items.ToArray();
            Outcome = Execute(action);
            if (_silent)
            {
                _unsynced = true;
                return;
            }

            // After a silent clear the observable still shows the old snapshot until a real change is announced.
            if (_unsynced && before.AsSpan().SequenceEqual(Items.ToArray()))
            {
                return;
            }

            _unsynced = false;
            RefreshCurrent();
        }

        /// <summary>Models <c>TouchAll</c>.</summary>
        public void TouchAll()
        {
            if (Interlocked.Exchange(ref _currentTouched, 1) != 0)
            {
                return;
            }

            RefreshCurrent();
        }

        /// <summary>Describes the model for failure output.</summary>
        /// <returns>The description.</returns>
        public string Describe() => $"items [{string.Join(",", Items)}] outcome {Outcome}";

        /// <summary>Models <c>Add</c>.</summary>
        /// <param name="value">The value.</param>
        public void Add(int value)
        {
            Items.Add(value);
            SetHistory([value], [], [value]);
        }

        /// <summary>Models <c>Insert</c>.</summary>
        /// <param name="index">The index.</param>
        /// <param name="value">The value.</param>
        public void Insert(int index, int value)
        {
            Items.Insert(index, value);
            SetHistory([value], [], [value]);
        }

        /// <summary>Models <c>AddRange</c>.</summary>
        /// <param name="values">The values.</param>
        public void AddRange(int[] values)
        {
            if (values.Length == 0)
            {
                return;
            }

            Items.AddRange(values);
            SetHistory(values, [], values);
        }

        /// <summary>Models <c>InsertRange</c>.</summary>
        /// <param name="index">The index.</param>
        /// <param name="values">The values.</param>
        public void InsertRange(int index, int[] values)
        {
            Items.InsertRange(index, values);
            if (values.Length > 0)
            {
                SetHistory(values, [], values);
            }
        }

        /// <summary>Models <c>Remove(item)</c>.</summary>
        /// <param name="value">The value.</param>
        /// <returns>Whether an item was removed.</returns>
        public bool Remove(int value)
        {
            var removed = Items.Remove(value);
            if (removed)
            {
                SetHistory([], [value], [value]);
            }

            return removed;
        }

        /// <summary>Models <c>RemoveAt</c>.</summary>
        /// <param name="index">The index.</param>
        public void RemoveAt(int index)
        {
            var item = Items[index];
            Items.RemoveAt(index);
            SetHistory([], [item], [item]);
        }

        /// <summary>Models <c>RemoveRange</c>.</summary>
        /// <param name="index">The index.</param>
        /// <param name="count">The count.</param>
        public void RemoveRange(int index, int count)
        {
            var removed = Items.GetRange(index, count);
            Items.RemoveRange(index, count);
            if (count > 0)
            {
                SetHistory([], removed, removed);
            }
        }

        /// <summary>Models <c>Remove(IEnumerable)</c>.</summary>
        /// <param name="values">The values.</param>
        public void RemoveEnumerable(int[] values)
        {
            var pending = new List<int>(values);
            var removed = new List<int>();
            var index = 0;
            while (index < Items.Count)
            {
                var match = pending.IndexOf(Items[index]);
                if (match < 0)
                {
                    index++;
                    continue;
                }

                pending.RemoveAt(match);
                removed.Add(Items[index]);
                Items.RemoveAt(index);
            }

            if (removed.Count > 0)
            {
                SetHistory([], removed, removed);
            }
        }

        /// <summary>Models <c>RemoveMany</c> with a modulo predicate.</summary>
        /// <param name="divisor">The divisor.</param>
        /// <returns>The number removed.</returns>
        public int RemoveMany(int divisor)
        {
            var removed = Items.FindAll(v => v % divisor == 0);
            if (removed.Count == 0)
            {
                return 0;
            }

            _ = Items.RemoveAll(v => v % divisor == 0);
            SetHistory([], removed, removed);
            return removed.Count;
        }

        /// <summary>Models <c>Clear</c>.</summary>
        public void Clear()
        {
            var old = new List<int>(Items);
            Items.Clear();
            SetHistory([], old, old);
        }

        /// <summary>Models <c>ClearWithoutDeallocation</c>.</summary>
        /// <param name="notify">Whether notifications are raised.</param>
        public void ClearWithoutDeallocation(bool notify)
        {
            if (notify)
            {
                Clear();
                return;
            }

            _silent = true;
            Items.Clear();
        }

        /// <summary>Models <c>Update</c>.</summary>
        /// <param name="oldValue">The value to find.</param>
        /// <param name="newValue">The replacement.</param>
        public void Update(int oldValue, int newValue)
        {
            var index = Items.IndexOf(oldValue);
            if (index < 0)
            {
                return;
            }

            Items[index] = newValue;
            Changed = [newValue];
        }

        /// <summary>Models the indexer setter.</summary>
        /// <param name="index">The index.</param>
        /// <param name="value">The value.</param>
        public void SetItem(int index, int value)
        {
            Items[index] = value;
            Changed = [value];
        }

        /// <summary>Models <c>Move</c>.</summary>
        /// <param name="oldIndex">The old index.</param>
        /// <param name="newIndex">The new index.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when either index is outside the list.</exception>
        public void Move(int oldIndex, int newIndex)
        {
            if (oldIndex < 0 || oldIndex >= Items.Count || newIndex < 0 || newIndex >= Items.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(oldIndex));
            }

            if (oldIndex == newIndex)
            {
                return;
            }

            var item = Items[oldIndex];
            Items.RemoveAt(oldIndex);
            Items.Insert(newIndex, item);
            Changed = [item];
        }

        /// <summary>Models <c>ReplaceAll</c>.</summary>
        /// <param name="values">The new items.</param>
        public void ReplaceAll(int[] values)
        {
            var old = new List<int>(Items);
            Items.Clear();
            Items.AddRange(values);
            SetHistory(values, old, old);
        }

        /// <summary>Models <c>Edit</c>.</summary>
        /// <param name="script">The script.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void RunEdit(EditStep[] script) => Run(() =>
        {
            var before = new List<int>(Items);
            ApplyScript(new EditableListWrapper<int>(Items), script);
            var added = MultisetDifference(Items, before);
            var removed = MultisetDifference(before, Items);

            // A pure reorder still counts as a change, so it replaces the history with empty added and removed sets.
            if (!before.SequenceEqual(Items))
            {
                SetHistory(added, removed, [.. added, .. removed]);
                HistoryOrderIsLoose = true;
            }
        });

        /// <summary>Models the non-generic <c>IList.Add</c>.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The index of the new item.</returns>
        public int NonGenericAdd(int value)
        {
            Add(value);
            return Items.Count - 1;
        }

        /// <summary>Returns the items of <paramref name="source"/> that are not matched one-for-one in <paramref name="other"/>.</summary>
        /// <param name="source">The items to reduce.</param>
        /// <param name="other">The items to subtract.</param>
        /// <returns>The remaining items in source order.</returns>
        private static int[] MultisetDifference(List<int> source, List<int> other)
        {
            var pool = new List<int>(other);
            var result = new List<int>();
            foreach (var item in source)
            {
                var index = pool.IndexOf(item);
                if (index < 0)
                {
                    result.Add(item);
                    continue;
                }

                pool.RemoveAt(index);
            }

            return [.. result];
        }

        /// <summary>Records the history collections for an operation.</summary>
        /// <param name="added">The added items.</param>
        /// <param name="removed">The removed items.</param>
        /// <param name="changed">The changed items.</param>
        private void SetHistory(IEnumerable<int> added, IEnumerable<int> removed, IEnumerable<int> changed)
        {
            Added = [.. added];
            Removed = [.. removed];
            Changed = [.. changed];
            HistoryOrderIsLoose = false;
        }

        /// <summary>Updates the snapshot the current-items observable should have seen.</summary>
        private void RefreshCurrent()
        {
            if (Volatile.Read(ref _currentTouched) == 0)
            {
                return;
            }

            CurrentExpected = [.. Items];
        }
    }
}
