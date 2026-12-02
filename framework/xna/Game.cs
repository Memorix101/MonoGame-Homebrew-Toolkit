// Microsoft.Xna.Framework.Game, after MonoGame 3.5's Game.cs (Ms-PL, see MonoGame/LICENSE.txt).
//
// Same public API and the same loop (Tick): fixed time step with catch-up (at most 500 ms),
// IsRunningSlowly after 5 frames of lag, the variable time step, components sorted by
// UpdateOrder/DrawOrder. The platform (window, clock, present) is the runtime core.
// Differences to MonoGame:
// - no GamePlatform; Services does not contain the platform or the graphics device service,
//   because typeof() is not translated yet (GraphicsDevice comes from the
//   GraphicsDeviceManager directly)
// - instead of sleeping until the next step, the loop waits for the time to pass (the
//   platform layer already waits for the vertical blank in Present)
// - with MGRT_FRAMES set (tests) every Tick advances exactly one TargetElapsedTime, so runs
//   are deterministic

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;

namespace Microsoft.Xna.Framework
{
    public class Game : IDisposable
    {
        private GameComponentCollection _components;
        private GameServiceContainer _services;

        private SortingFilteringCollection<IDrawable> _drawables =
            new SortingFilteringCollection<IDrawable>(
                d => d.Visible,
                (d, handler) => d.VisibleChanged += handler,
                (d, handler) => d.VisibleChanged -= handler,
                (d1, d2) => Comparer<int>.Default.Compare(d1.DrawOrder, d2.DrawOrder),
                (d, handler) => d.DrawOrderChanged += handler,
                (d, handler) => d.DrawOrderChanged -= handler);

        private SortingFilteringCollection<IUpdateable> _updateables =
            new SortingFilteringCollection<IUpdateable>(
                u => u.Enabled,
                (u, handler) => u.EnabledChanged += handler,
                (u, handler) => u.EnabledChanged -= handler,
                (u1, u2) => Comparer<int>.Default.Compare(u1.UpdateOrder, u2.UpdateOrder),
                (u, handler) => u.UpdateOrderChanged += handler,
                (u, handler) => u.UpdateOrderChanged -= handler);

        internal GraphicsDeviceManager graphicsDeviceManager;

        private bool _initialized;
        private bool _isFixedTimeStep = true;
        private TimeSpan _targetElapsedTime = TimeSpan.FromTicks(166667); // 60fps
        private TimeSpan _inactiveSleepTime = TimeSpan.FromSeconds(0.02);
        private TimeSpan _maxElapsedTime = TimeSpan.FromMilliseconds(500);
        private bool _suppressDraw;
        private bool _exitRequested;
        private bool _isDisposed;

        private readonly GameTime _gameTime = new GameTime();
        private TimeSpan _accumulatedElapsedTime;
        private long _previousTicks;
        private int _updateFrameLag;
        private readonly bool _deterministic;

        public Game()
        {
            _instance = this;
            _services = new GameServiceContainer();
            _components = new GameComponentCollection();
            _content = new Content.ContentManager(_services);
            Window = new GameWindow();
            Window.game = this;
            _deterministic = Native.mgrt_core_deterministic() != 0;
        }

        public void Dispose()
        {
            Dispose(true);
            Raise(Disposed, EventArgs.Empty);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_isDisposed)
            {
                if (disposing)
                {
                    for (int i = 0; i < _components.Count; i++)
                    {
                        var disposable = _components[i] as IDisposable;
                        if (disposable != null)
                            disposable.Dispose();
                    }
                    _components = null;
                    if (_content != null)
                    {
                        _content.Dispose();
                        _content = null;
                    }
                }
                _isDisposed = true;
                _instance = null;
            }
        }

        private static Game _instance;
        internal static Game Instance { get { return _instance; } }

        public GameComponentCollection Components { get { return _components; } }

        public TimeSpan InactiveSleepTime
        {
            get { return _inactiveSleepTime; }
            set
            {
                if (value < TimeSpan.Zero) throw new ArgumentOutOfRangeException("The time must be positive.");
                _inactiveSleepTime = value;
            }
        }

        public TimeSpan MaxElapsedTime
        {
            get { return _maxElapsedTime; }
            set
            {
                if (value < TimeSpan.Zero) throw new ArgumentOutOfRangeException("The time must be positive.");
                if (value < _targetElapsedTime) throw new ArgumentOutOfRangeException("The time must be at least TargetElapsedTime");
                _maxElapsedTime = value;
            }
        }

        public bool IsActive { get { return true; } }
        // XNA hides the cursor unless the game shows it.
        private bool _isMouseVisible;
        public bool IsMouseVisible
        {
            get { return _isMouseVisible; }
            set { _isMouseVisible = value; Native.mgrt_core_mouse_visible(value ? 1 : 0); }
        }

        public TimeSpan TargetElapsedTime
        {
            get { return _targetElapsedTime; }
            set
            {
                if (value <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("The time must be positive and non-zero.");
                _targetElapsedTime = value;
            }
        }

        public bool IsFixedTimeStep
        {
            get { return _isFixedTimeStep; }
            set { _isFixedTimeStep = value; }
        }

        public GameServiceContainer Services { get { return _services; } }

        private Content.ContentManager _content;

        public Content.ContentManager Content
        {
            get { return _content; }
            set
            {
                if (value == null) throw new ArgumentNullException();
                _content = value;
            }
        }

        public GraphicsDevice GraphicsDevice
        {
            get { return graphicsDeviceManager != null ? graphicsDeviceManager.GraphicsDevice : null; }
        }

        public GameWindow Window { get; private set; }

        internal bool Initialized { get { return _initialized; } }

        public event EventHandler<EventArgs> Activated;
        public event EventHandler<EventArgs> Deactivated;
        public event EventHandler<EventArgs> Disposed;
        public event EventHandler<EventArgs> Exiting;

        public void Exit()
        {
            _exitRequested = true;
            _suppressDraw = true;
        }

        public void ResetElapsedTime()
        {
            _previousTicks = Now();
            _accumulatedElapsedTime = TimeSpan.Zero;
            _gameTime.ElapsedGameTime = TimeSpan.Zero;
            _updateFrameLag = 0;
        }

        public void SuppressDraw() { _suppressDraw = true; }

        public void RunOneFrame()
        {
            if (!_initialized)
            {
                DoInitialize();
                _initialized = true;
            }
            BeginRun();
            Tick();
            EndRun();
        }

        public void Run()
        {
            int backWidth = graphicsDeviceManager != null ? graphicsDeviceManager.PreferredBackBufferWidth : GraphicsDeviceManager.DefaultBackBufferWidth;
            int backHeight = graphicsDeviceManager != null ? graphicsDeviceManager.PreferredBackBufferHeight : GraphicsDeviceManager.DefaultBackBufferHeight;
            if (Native.mgrt_core_game_init(backWidth, backHeight) == 0) return;
            Native.mgrt_core_mouse_visible(_isMouseVisible ? 1 : 0);
            if (graphicsDeviceManager != null) graphicsDeviceManager.CreateDevice();

            if (!_initialized)
            {
                DoInitialize();
                _initialized = true;
            }

            BeginRun();
            // as MonoGame (and XNA): one Update before the first frame, with a zero GameTime
            DoUpdate(new GameTime());
            _previousTicks = Now();
            while (!_exitRequested && Native.mgrt_core_should_quit() == 0)
                Tick();
            EndRun();
            DoExiting();
            Native.mgrt_core_game_end();
        }

        // 100 ns ticks of the platform clock.
        private static long Now() { return Native.mgrt_core_time_us() * 10; }

        public void Tick()
        {
        RetryTick:

            // Advance the accumulated elapsed time.
            if (_deterministic)
            {
                _accumulatedElapsedTime += _targetElapsedTime;
            }
            else
            {
                var currentTicks = Now();
                _accumulatedElapsedTime += TimeSpan.FromTicks(currentTicks - _previousTicks);
                _previousTicks = currentTicks;
            }

            // In the fixed timestep mode, wait until enough time has elapsed for an update.
            if (IsFixedTimeStep && _accumulatedElapsedTime < TargetElapsedTime)
                goto RetryTick;

            // Do not allow any update to take longer than our maximum.
            if (_accumulatedElapsedTime > _maxElapsedTime)
                _accumulatedElapsedTime = _maxElapsedTime;

            if (IsFixedTimeStep)
            {
                _gameTime.ElapsedGameTime = TargetElapsedTime;
                var stepCount = 0;

                // Perform as many full fixed length time steps as we can.
                while (_accumulatedElapsedTime >= TargetElapsedTime && !_exitRequested)
                {
                    _gameTime.TotalGameTime += TargetElapsedTime;
                    _accumulatedElapsedTime -= TargetElapsedTime;
                    ++stepCount;

                    DoUpdate(_gameTime);
                }

                // Every update after the first accumulates lag
                _updateFrameLag += Math.Max(0, stepCount - 1);

                // If we think we are running slowly, wait until the lag clears before resetting it
                if (_gameTime.IsRunningSlowly)
                {
                    if (_updateFrameLag == 0)
                        _gameTime.IsRunningSlowly = false;
                }
                else if (_updateFrameLag >= 5)
                {
                    // If we lag more than 5 frames, start thinking we are running slowly
                    _gameTime.IsRunningSlowly = true;
                }

                // Every time we just do one update and one draw, then we are not running slowly, so decrease the lag
                if (stepCount == 1 && _updateFrameLag > 0)
                    _updateFrameLag--;

                // Draw needs to know the total elapsed time that occured for the fixed length updates.
                _gameTime.ElapsedGameTime = TimeSpan.FromTicks(TargetElapsedTime.Ticks * stepCount);
            }
            else
            {
                // Perform a single variable length update.
                _gameTime.ElapsedGameTime = _accumulatedElapsedTime;
                _gameTime.TotalGameTime += _accumulatedElapsedTime;
                _accumulatedElapsedTime = TimeSpan.Zero;

                DoUpdate(_gameTime);
            }

            // Draw unless the update suppressed it.
            if (_suppressDraw)
                _suppressDraw = false;
            else
                DoDraw(_gameTime);
        }

        protected virtual bool BeginDraw() { return true; }

        protected virtual void EndDraw()
        {
            if (GraphicsDevice != null) GraphicsDevice.Present();
            else Native.mgrt_core_present();
        }

        protected virtual void BeginRun() { }
        protected virtual void EndRun() { }
        protected virtual void LoadContent() { }
        protected virtual void UnloadContent() { }

        protected virtual void Initialize()
        {
            // All GameComponents in Components at the time Initialize() is called are initialized.
            InitializeExistingComponents();
            if (GraphicsDevice != null)
                LoadContent();
        }

        private static readonly Action<IDrawable, GameTime> DrawAction =
            (drawable, gameTime) => drawable.Draw(gameTime);

        protected virtual void Draw(GameTime gameTime)
        {
            _drawables.ForEachFilteredItem(DrawAction, gameTime);
        }

        private static readonly Action<IUpdateable, GameTime> UpdateAction =
            (updateable, gameTime) => updateable.Update(gameTime);

        protected virtual void Update(GameTime gameTime)
        {
            _updateables.ForEachFilteredItem(UpdateAction, gameTime);
        }

        protected virtual void OnExiting(object sender, EventArgs args) { Raise(Exiting, args); }
        protected virtual void OnActivated(object sender, EventArgs args) { Raise(Activated, args); }
        protected virtual void OnDeactivated(object sender, EventArgs args) { Raise(Deactivated, args); }

        private void Components_ComponentAdded(object sender, GameComponentCollectionEventArgs e)
        {
            // Since we only subscribe to ComponentAdded after the graphics devices are set up,
            // it is safe to just blindly call Initialize.
            e.GameComponent.Initialize();
            CategorizeComponent(e.GameComponent);
        }

        private void Components_ComponentRemoved(object sender, GameComponentCollectionEventArgs e)
        {
            DecategorizeComponent(e.GameComponent);
        }

        internal void DoUpdate(GameTime gameTime)
        {
            FrameworkDispatcher.Update();
            Update(gameTime);
        }

        internal void DoDraw(GameTime gameTime)
        {
            // Draw and EndDraw should not be called if BeginDraw returns false.
            if (BeginDraw())
            {
                Draw(gameTime);
                EndDraw();
            }
        }

        internal void DoInitialize()
        {
            Initialize();

            // After virtual Initialize(...): categorize components into IUpdateable and
            // IDrawable lists and keep them synced.
            CategorizeComponents();
            _components.ComponentAdded += Components_ComponentAdded;
            _components.ComponentRemoved += Components_ComponentRemoved;
        }

        internal void DoExiting()
        {
            OnExiting(this, EventArgs.Empty);
            UnloadContent();
        }

        private void InitializeExistingComponents()
        {
            var copy = new IGameComponent[Components.Count];
            Components.CopyTo(copy, 0);
            foreach (var component in copy)
                component.Initialize();
        }

        private void CategorizeComponents()
        {
            DecategorizeComponents();
            for (int i = 0; i < Components.Count; ++i)
                CategorizeComponent(Components[i]);
        }

        private void DecategorizeComponents()
        {
            _updateables.Clear();
            _drawables.Clear();
        }

        private void CategorizeComponent(IGameComponent component)
        {
            if (component is IUpdateable)
                _updateables.Add((IUpdateable)component);
            if (component is IDrawable)
                _drawables.Add((IDrawable)component);
        }

        private void DecategorizeComponent(IGameComponent component)
        {
            if (component is IUpdateable)
                _updateables.Remove((IUpdateable)component);
            if (component is IDrawable)
                _drawables.Remove((IDrawable)component);
        }

        private void Raise<TEventArgs>(EventHandler<TEventArgs> handler, TEventArgs e)
            where TEventArgs : EventArgs
        {
            if (handler != null)
                handler(this, e);
        }

        /// <summary>
        /// The SortingFilteringCollection class provides efficient, reusable
        /// sorting and filtering based on a configurable sort comparer, filter
        /// predicate, and associate change events.
        /// </summary>
        class SortingFilteringCollection<T> : ICollection<T>
        {
            private readonly List<T> _items;
            private readonly List<AddJournalEntry<T>> _addJournal;
            private readonly Comparison<AddJournalEntry<T>> _addJournalSortComparison;
            private readonly List<int> _removeJournal;
            private readonly List<T> _cachedFilteredItems;
            private bool _shouldRebuildCache;

            private readonly Predicate<T> _filter;
            private readonly Comparison<T> _sort;
            private readonly Action<T, EventHandler<EventArgs>> _filterChangedSubscriber;
            private readonly Action<T, EventHandler<EventArgs>> _filterChangedUnsubscriber;
            private readonly Action<T, EventHandler<EventArgs>> _sortChangedSubscriber;
            private readonly Action<T, EventHandler<EventArgs>> _sortChangedUnsubscriber;

            public SortingFilteringCollection(
                Predicate<T> filter,
                Action<T, EventHandler<EventArgs>> filterChangedSubscriber,
                Action<T, EventHandler<EventArgs>> filterChangedUnsubscriber,
                Comparison<T> sort,
                Action<T, EventHandler<EventArgs>> sortChangedSubscriber,
                Action<T, EventHandler<EventArgs>> sortChangedUnsubscriber)
            {
                _items = new List<T>();
                _addJournal = new List<AddJournalEntry<T>>();
                _removeJournal = new List<int>();
                _cachedFilteredItems = new List<T>();
                _shouldRebuildCache = true;

                _filter = filter;
                _filterChangedSubscriber = filterChangedSubscriber;
                _filterChangedUnsubscriber = filterChangedUnsubscriber;
                _sort = sort;
                _sortChangedSubscriber = sortChangedSubscriber;
                _sortChangedUnsubscriber = sortChangedUnsubscriber;

                _addJournalSortComparison = CompareAddJournalEntry;
            }

            private int CompareAddJournalEntry(AddJournalEntry<T> x, AddJournalEntry<T> y)
            {
                int result = _sort(x.Item, y.Item);
                if (result != 0)
                    return result;
                return x.Order - y.Order;
            }

            public void ForEachFilteredItem<TUserData>(Action<T, TUserData> action, TUserData userData)
            {
                if (_shouldRebuildCache)
                {
                    ProcessRemoveJournal();
                    ProcessAddJournal();

                    // Rebuild the cache
                    _cachedFilteredItems.Clear();
                    for (int i = 0; i < _items.Count; ++i)
                        if (_filter(_items[i]))
                            _cachedFilteredItems.Add(_items[i]);

                    _shouldRebuildCache = false;
                }

                for (int i = 0; i < _cachedFilteredItems.Count; ++i)
                    action(_cachedFilteredItems[i], userData);

                // If the cache was invalidated as a result of processing items,
                // now is a good time to clear it and give the GC (more of) a
                // chance to do its thing.
                if (_shouldRebuildCache)
                    _cachedFilteredItems.Clear();
            }

            public void Add(T item)
            {
                // NOTE: We subscribe to item events after items in _addJournal
                //       have been merged.
                _addJournal.Add(new AddJournalEntry<T>(_addJournal.Count, item));
                InvalidateCache();
            }

            public bool Remove(T item)
            {
                if (_addJournal.Remove(AddJournalEntry<T>.CreateKey(item)))
                    return true;

                var index = _items.IndexOf(item);
                if (index >= 0)
                {
                    UnsubscribeFromItemEvents(item);
                    _removeJournal.Add(index);
                    InvalidateCache();
                    return true;
                }
                return false;
            }

            public void Clear()
            {
                for (int i = 0; i < _items.Count; ++i)
                {
                    _filterChangedUnsubscriber(_items[i], Item_FilterPropertyChanged);
                    _sortChangedUnsubscriber(_items[i], Item_SortPropertyChanged);
                }

                _addJournal.Clear();
                _removeJournal.Clear();
                _items.Clear();

                InvalidateCache();
            }

            public bool Contains(T item)
            {
                return _items.Contains(item);
            }

            public void CopyTo(T[] array, int arrayIndex)
            {
                _items.CopyTo(array, arrayIndex);
            }

            public int Count
            {
                get { return _items.Count; }
            }

            public bool IsReadOnly
            {
                get { return false; }
            }

            public IEnumerator<T> GetEnumerator()
            {
                return _items.GetEnumerator();
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
            {
                return ((System.Collections.IEnumerable)_items).GetEnumerator();
            }

            private static readonly Comparison<int> RemoveJournalSortComparison =
                (x, y) => Comparer<int>.Default.Compare(y, x); // Sort high to low
            private void ProcessRemoveJournal()
            {
                if (_removeJournal.Count == 0)
                    return;

                // Remove items in reverse.  (Technically there exist faster
                // ways to bulk-remove from a variable-length array, but List<T>
                // does not provide such a method.)
                _removeJournal.Sort(RemoveJournalSortComparison);
                for (int i = 0; i < _removeJournal.Count; ++i)
                    _items.RemoveAt(_removeJournal[i]);
                _removeJournal.Clear();
            }

            private void ProcessAddJournal()
            {
                if (_addJournal.Count == 0)
                    return;

                // Prepare the _addJournal to be merge-sorted with _items.
                // _items is already sorted (because it is always sorted).
                _addJournal.Sort(_addJournalSortComparison);

                int iAddJournal = 0;
                int iItems = 0;

                while (iItems < _items.Count && iAddJournal < _addJournal.Count)
                {
                    var addJournalItem = _addJournal[iAddJournal].Item;
                    // If addJournalItem is less than (belongs before)
                    // _items[iItems], insert it.
                    if (_sort(addJournalItem, _items[iItems]) < 0)
                    {
                        SubscribeToItemEvents(addJournalItem);
                        _items.Insert(iItems, addJournalItem);
                        ++iAddJournal;
                    }
                    // Always increment iItems, either because we inserted and
                    // need to move past the insertion, or because we didn't
                    // insert and need to consider the next element.
                    ++iItems;
                }

                // If _addJournal had any "tail" items, append them all now.
                for (; iAddJournal < _addJournal.Count; ++iAddJournal)
                {
                    var addJournalItem = _addJournal[iAddJournal].Item;
                    SubscribeToItemEvents(addJournalItem);
                    _items.Add(addJournalItem);
                }

                _addJournal.Clear();
            }

            private void SubscribeToItemEvents(T item)
            {
                _filterChangedSubscriber(item, Item_FilterPropertyChanged);
                _sortChangedSubscriber(item, Item_SortPropertyChanged);
            }

            private void UnsubscribeFromItemEvents(T item)
            {
                _filterChangedUnsubscriber(item, Item_FilterPropertyChanged);
                _sortChangedUnsubscriber(item, Item_SortPropertyChanged);
            }

            private void InvalidateCache()
            {
                _shouldRebuildCache = true;
            }

            private void Item_FilterPropertyChanged(object sender, EventArgs e)
            {
                InvalidateCache();
            }

            private void Item_SortPropertyChanged(object sender, EventArgs e)
            {
                var item = (T)sender;
                var index = _items.IndexOf(item);

                _addJournal.Add(new AddJournalEntry<T>(_addJournal.Count, item));
                _removeJournal.Add(index);

                // Until the item is back in place, we don't care about its
                // events.  We will re-subscribe when _addJournal is processed.
                UnsubscribeFromItemEvents(item);
                InvalidateCache();
            }
        }

        private struct AddJournalEntry<T>
        {
            public readonly int Order;
            public readonly T Item;

            public AddJournalEntry(int order, T item)
            {
                Order = order;
                Item = item;
            }

            public static AddJournalEntry<T> CreateKey(T item)
            {
                return new AddJournalEntry<T>(-1, item);
            }

            public override int GetHashCode()
            {
                return Item.GetHashCode();
            }

            public override bool Equals(object obj)
            {
                if (!(obj is AddJournalEntry<T>))
                    return false;

                return object.Equals(Item, ((AddJournalEntry<T>)obj).Item);
            }
        }
    }

    // XNA's FrameworkDispatcher: Game calls it before every Update (MediaPlayer events).
    public static class FrameworkDispatcher
    {
        public static void Update()
        {
            Media.MediaPlayer.Poll();
            Audio.DynamicSoundEffectInstance.UpdatePlaying();
        }
    }

    public class GameWindow
    {
        internal Game game;

        public string Title { get; set; }
        public bool AllowUserResizing { get; set; }

        // As MonoGame on the desktop: always landscape.
        public DisplayOrientation CurrentOrientation { get { return DisplayOrientation.LandscapeLeft; } }

        // The client area has the size of the back buffer (the scaling layer fits it to the
        // screen). MonoGame puts the window's position on the desktop into X and Y; here they
        // are 0.
        public Rectangle ClientBounds
        {
            get
            {
                var gdm = game != null ? game.graphicsDeviceManager : null;
                if (gdm == null)
                    return new Rectangle(0, 0, GraphicsDeviceManager.DefaultBackBufferWidth, GraphicsDeviceManager.DefaultBackBufferHeight);
                return new Rectangle(0, 0, gdm.PreferredBackBufferWidth, gdm.PreferredBackBufferHeight);
            }
        }
    }

}
