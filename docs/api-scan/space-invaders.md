# API scan: space-invaders

Verdict: **runs**

Sources: 7 files, 706 lines. Distinct external APIs: 121 (XNA 97, BCL 24, third party 0).

## Missing XNA APIs (0)

None.

## Missing BCL APIs (0)

None.

## Supported APIs (121)

- `F:Microsoft.Xna.Framework.Graphics.BlendState.AlphaBlend`
- `F:Microsoft.Xna.Framework.Graphics.SpriteSortMode.Deferred`
- `F:Microsoft.Xna.Framework.Input.Buttons.A`
- `F:Microsoft.Xna.Framework.Input.Buttons.Back`
- `F:Microsoft.Xna.Framework.Input.Buttons.Start`
- `F:Microsoft.Xna.Framework.Input.ButtonState.Pressed`
- `F:Microsoft.Xna.Framework.Input.Keys.A`
- `F:Microsoft.Xna.Framework.Input.Keys.D`
- `F:Microsoft.Xna.Framework.Input.Keys.Enter`
- `F:Microsoft.Xna.Framework.Input.Keys.Escape`
- `F:Microsoft.Xna.Framework.Input.Keys.Left`
- `F:Microsoft.Xna.Framework.Input.Keys.Right`
- `F:Microsoft.Xna.Framework.Input.Keys.Space`
- `F:Microsoft.Xna.Framework.PlayerIndex.One`
- `F:Microsoft.Xna.Framework.Rectangle.Height`
- `F:Microsoft.Xna.Framework.Rectangle.Width`
- `F:Microsoft.Xna.Framework.Vector2.X`
- `F:Microsoft.Xna.Framework.Vector2.Y`
- `F:System.String.Empty`
- `M:Microsoft.Xna.Framework.Audio.SoundEffect.Play`
- `M:Microsoft.Xna.Framework.Content.ContentManager.Load``1(System.String)`
- `M:Microsoft.Xna.Framework.Game.#ctor`
- `M:Microsoft.Xna.Framework.Game.Draw(Microsoft.Xna.Framework.GameTime)`
- `M:Microsoft.Xna.Framework.Game.Exit`
- `M:Microsoft.Xna.Framework.Game.Initialize`
- `M:Microsoft.Xna.Framework.Game.LoadContent`
- `M:Microsoft.Xna.Framework.Game.Run`
- `M:Microsoft.Xna.Framework.Game.UnloadContent`
- `M:Microsoft.Xna.Framework.Game.Update(Microsoft.Xna.Framework.GameTime)`
- `M:Microsoft.Xna.Framework.Graphics.GraphicsDevice.Clear(Microsoft.Xna.Framework.Color)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.#ctor(Microsoft.Xna.Framework.Graphics.GraphicsDevice)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Begin(Microsoft.Xna.Framework.Graphics.SpriteSortMode,Microsoft.Xna.Framework.Graphics.BlendState,Microsoft.Xna.Framework.Graphics.SamplerState,Microsoft.Xna.Framework.Graphics.DepthStencilState,Microsoft.Xna.Framework.Graphics.RasterizerState,Microsoft.Xna.Framework.Graphics.Effect,System.Nullable{Microsoft.Xna.Framework.Matrix})`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Draw(Microsoft.Xna.Framework.Graphics.Texture2D,Microsoft.Xna.Framework.Rectangle,System.Nullable{Microsoft.Xna.Framework.Rectangle},Microsoft.Xna.Framework.Color)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Draw(Microsoft.Xna.Framework.Graphics.Texture2D,Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Color)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Draw(Microsoft.Xna.Framework.Graphics.Texture2D,Microsoft.Xna.Framework.Vector2,System.Nullable{Microsoft.Xna.Framework.Rectangle},Microsoft.Xna.Framework.Color)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.DrawString(Microsoft.Xna.Framework.Graphics.SpriteFont,System.String,Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Color)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.End`
- `M:Microsoft.Xna.Framework.Graphics.SpriteFont.MeasureString(System.String)`
- `M:Microsoft.Xna.Framework.Graphics.Viewport.#ctor(System.Int32,System.Int32,System.Int32,System.Int32)`
- `M:Microsoft.Xna.Framework.GraphicsDeviceManager.#ctor(Microsoft.Xna.Framework.Game)`
- `M:Microsoft.Xna.Framework.Input.GamePad.GetState(Microsoft.Xna.Framework.PlayerIndex)`
- `M:Microsoft.Xna.Framework.Input.GamePadState.IsButtonDown(Microsoft.Xna.Framework.Input.Buttons)`
- `M:Microsoft.Xna.Framework.Input.GamePadState.IsButtonUp(Microsoft.Xna.Framework.Input.Buttons)`
- `M:Microsoft.Xna.Framework.Input.Keyboard.GetState`
- `M:Microsoft.Xna.Framework.Input.KeyboardState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys)`
- `M:Microsoft.Xna.Framework.MathHelper.Clamp(System.Single,System.Single,System.Single)`
- `M:Microsoft.Xna.Framework.Media.MediaPlayer.Play(Microsoft.Xna.Framework.Media.Song)`
- `M:Microsoft.Xna.Framework.Rectangle.#ctor(System.Int32,System.Int32,System.Int32,System.Int32)`
- `M:Microsoft.Xna.Framework.Rectangle.Intersects(Microsoft.Xna.Framework.Rectangle)`
- `M:Microsoft.Xna.Framework.Vector2.#ctor(System.Single,System.Single)`
- `M:System.Collections.Generic.List`1.#ctor`
- `M:System.Collections.Generic.List`1.Add(`0)`
- `M:System.Collections.Generic.List`1.Clear`
- `M:System.Collections.Generic.List`1.Enumerator.MoveNext`
- `M:System.Collections.Generic.List`1.GetEnumerator`
- `M:System.Collections.Generic.List`1.RemoveAt(System.Int32)`
- `M:System.Diagnostics.Debug.WriteLine(System.String)`
- `M:System.IDisposable.Dispose`
- `M:System.Int32.ToString(System.String)`
- `M:System.Random.#ctor`
- `M:System.Random.Next(System.Int32,System.Int32)`
- `P:Microsoft.Xna.Framework.Color.Black`
- `P:Microsoft.Xna.Framework.Color.White`
- `P:Microsoft.Xna.Framework.Content.ContentManager.RootDirectory`
- `P:Microsoft.Xna.Framework.Game.Content`
- `P:Microsoft.Xna.Framework.Game.GraphicsDevice`
- `P:Microsoft.Xna.Framework.Game.Window`
- `P:Microsoft.Xna.Framework.GameTime.ElapsedGameTime`
- `P:Microsoft.Xna.Framework.GameWindow.ClientBounds`
- `P:Microsoft.Xna.Framework.GameWindow.Title`
- `P:Microsoft.Xna.Framework.Graphics.GraphicsDevice.Viewport`
- `P:Microsoft.Xna.Framework.Graphics.Texture2D.Bounds`
- `P:Microsoft.Xna.Framework.Graphics.Texture2D.Height`
- `P:Microsoft.Xna.Framework.Graphics.Texture2D.Width`
- `P:Microsoft.Xna.Framework.GraphicsDeviceManager.IsFullScreen`
- `P:Microsoft.Xna.Framework.GraphicsDeviceManager.PreferredBackBufferHeight`
- `P:Microsoft.Xna.Framework.GraphicsDeviceManager.PreferredBackBufferWidth`
- `P:Microsoft.Xna.Framework.Input.GamePadDPad.Left`
- `P:Microsoft.Xna.Framework.Input.GamePadDPad.Right`
- `P:Microsoft.Xna.Framework.Input.GamePadState.DPad`
- `P:Microsoft.Xna.Framework.Input.GamePadState.ThumbSticks`
- `P:Microsoft.Xna.Framework.Input.GamePadThumbSticks.Left`
- `P:Microsoft.Xna.Framework.Media.MediaPlayer.IsRepeating`
- `P:Microsoft.Xna.Framework.Vector2.Zero`
- `P:System.Collections.Generic.List`1.Count`
- `P:System.Collections.Generic.List`1.Enumerator.Current`
- `P:System.Collections.Generic.List`1.Item(System.Int32)`
- `P:System.TimeSpan.TotalSeconds`
- `T:Microsoft.Xna.Framework.Audio.SoundEffect`
- `T:Microsoft.Xna.Framework.Color`
- `T:Microsoft.Xna.Framework.Content.ContentManager`
- `T:Microsoft.Xna.Framework.Game`
- `T:Microsoft.Xna.Framework.GameTime`
- `T:Microsoft.Xna.Framework.Graphics.BlendState`
- `T:Microsoft.Xna.Framework.Graphics.SpriteBatch`
- `T:Microsoft.Xna.Framework.Graphics.SpriteFont`
- `T:Microsoft.Xna.Framework.Graphics.SpriteSortMode`
- `T:Microsoft.Xna.Framework.Graphics.Texture2D`
- `T:Microsoft.Xna.Framework.Graphics.Viewport`
- `T:Microsoft.Xna.Framework.GraphicsDeviceManager`
- `T:Microsoft.Xna.Framework.Input.Buttons`
- `T:Microsoft.Xna.Framework.Input.ButtonState`
- `T:Microsoft.Xna.Framework.Input.GamePad`
- `T:Microsoft.Xna.Framework.Input.GamePadState`
- `T:Microsoft.Xna.Framework.Input.Keyboard`
- `T:Microsoft.Xna.Framework.Input.KeyboardState`
- `T:Microsoft.Xna.Framework.Input.Keys`
- `T:Microsoft.Xna.Framework.MathHelper`
- `T:Microsoft.Xna.Framework.Media.MediaPlayer`
- `T:Microsoft.Xna.Framework.Media.Song`
- `T:Microsoft.Xna.Framework.PlayerIndex`
- `T:Microsoft.Xna.Framework.Rectangle`
- `T:Microsoft.Xna.Framework.Vector2`
- `T:System.Boolean`
- `T:System.Collections.Generic.List`1`
- `T:System.Diagnostics.Debug`
- `T:System.Int32`
- `T:System.Random`
- `T:System.Single`
- `T:System.String`
- `T:System.Void`

