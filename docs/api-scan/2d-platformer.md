# API scan: 2d-platformer

Verdict: **blocked (System.Linq)**

Sources: 23 files, 2599 lines. Distinct external APIs: 392 (XNA 180, BCL 157, third party 55).

Libraries scanned on the IL level (FarseerPhysics MonoGame, DebugView MonoGame): 512 of 1775 methods reachable from the game.

## Blocked features

| Feature | Uses | Where |
|---|---|---|
| System.Linq | 4 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.DebugViewXNA::DrawPerformanceGraph (T:System.Linq.Enumerable)`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.DebugViewXNA::DrawPerformanceGraph (M:System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable{System.Single}))`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.DebugViewXNA::DrawPerformanceGraph (M:System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable{System.Single}))`, +1 |

## Missing XNA APIs (24)

| API | Uses | Where |
|---|---|---|
| `F:Microsoft.Xna.Framework.Graphics.VertexPositionColor.Color` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::AddVertex` |
| `F:Microsoft.Xna.Framework.Graphics.VertexPositionColor.Position` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::AddVertex` |
| `M:Microsoft.Xna.Framework.Graphics.BasicEffect.#ctor(Microsoft.Xna.Framework.Graphics.GraphicsDevice)` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::.ctor` |
| `M:Microsoft.Xna.Framework.Graphics.EffectPass.Apply` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `M:Microsoft.Xna.Framework.Graphics.GraphicsDevice.DrawUserPrimitives``1(Microsoft.Xna.Framework.Graphics.PrimitiveType,``0[],System.Int32,System.Int32)` | 2 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::FlushLines`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::FlushTriangles` |
| `M:Microsoft.Xna.Framework.Graphics.Texture2D.#ctor(Microsoft.Xna.Framework.Graphics.GraphicsDevice,System.Int32,System.Int32)` | 1 | `Core/SpriteBatchEx.cs:88` |
| `M:Microsoft.Xna.Framework.Graphics.Texture2D.SetData``1(``0[])` | 1 | `Core/SpriteBatchEx.cs:91` |
| `P:Microsoft.Xna.Framework.Graphics.BasicEffect.Projection` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `P:Microsoft.Xna.Framework.Graphics.BasicEffect.VertexColorEnabled` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::.ctor` |
| `P:Microsoft.Xna.Framework.Graphics.BasicEffect.View` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `P:Microsoft.Xna.Framework.Graphics.Effect.CurrentTechnique` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `P:Microsoft.Xna.Framework.Graphics.EffectPassCollection.Item(System.Int32)` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `P:Microsoft.Xna.Framework.Graphics.EffectTechnique.Passes` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `P:Microsoft.Xna.Framework.Graphics.GraphicsDevice.DepthStencilState` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.DebugViewXNA::RenderDebugData` |
| `P:Microsoft.Xna.Framework.Graphics.GraphicsDevice.RasterizerState` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.DebugViewXNA::RenderDebugData` |
| `P:Microsoft.Xna.Framework.Graphics.GraphicsDevice.SamplerStates` | 2 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::FlushLines`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::FlushTriangles` |
| `P:Microsoft.Xna.Framework.Graphics.SamplerStateCollection.Item(System.Int32)` | 2 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::FlushLines`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::FlushTriangles` |
| `T:Microsoft.Xna.Framework.Graphics.BasicEffect` | 3 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::.ctor`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `T:Microsoft.Xna.Framework.Graphics.EffectPass` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `T:Microsoft.Xna.Framework.Graphics.EffectPassCollection` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `T:Microsoft.Xna.Framework.Graphics.EffectTechnique` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::Begin` |
| `T:Microsoft.Xna.Framework.Graphics.PrimitiveType` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::AddVertex` |
| `T:Microsoft.Xna.Framework.Graphics.SamplerStateCollection` | 2 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::FlushLines`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::FlushTriangles` |
| `T:Microsoft.Xna.Framework.Graphics.VertexPositionColor` | 5 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::.ctor`, `DebugView MonoGame.dll!FarseerPhysics.DebugView.PrimitiveBatch::AddVertex`, +2 |

## Missing BCL APIs (57)

| API | Uses | Where |
|---|---|---|
| `M:System.Array.Copy(System.Array,System.Array,System.Int32)` | 3 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTreeBroadPhase::QueryCallback`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::AllocateNode`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTreeBroadPhase::BufferMove` |
| `M:System.Array.Sort``1(``0[],System.Int32,System.Int32)` | 1 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTreeBroadPhase::UpdatePairs` |
| `M:System.CharEnumerator.MoveNext` | 1 | `Level/Level.cs:125` |
| `M:System.Collections.Generic.HashSet`1.#ctor` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Fixture::.ctor`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::.ctor` |
| `M:System.Collections.Generic.HashSet`1.Add(`0)` | 3 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::AddBody`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::RemoveBody`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::RemoveJoint` |
| `M:System.Collections.Generic.HashSet`1.Clear` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedBodies`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedJoints`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessRemovedBodies`, +1 |
| `M:System.Collections.Generic.HashSet`1.Contains(`0)` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Fixture::IsFixtureIgnored`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::AddBody`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::RemoveBody`, +1 |
| `M:System.Collections.Generic.HashSet`1.Enumerator.MoveNext` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedBodies`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedJoints`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessRemovedBodies`, +1 |
| `M:System.Collections.Generic.HashSet`1.GetEnumerator` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedBodies`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedJoints`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessRemovedBodies`, +1 |
| `M:System.Collections.Generic.Queue`1.#ctor(System.Int32)` | 1 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::.ctor` |
| `M:System.Collections.Generic.Queue`1.Dequeue` | 1 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Contacts.Contact::Create` |
| `M:System.Collections.Generic.Queue`1.Enqueue(`0)` | 1 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Contacts.Contact::Destroy` |
| `M:System.Collections.Generic.Stack`1.#ctor(System.Int32)` | 1 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::.ctor` |
| `M:System.Collections.Generic.Stack`1.Clear` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::Query`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::RayCast` |
| `M:System.Collections.Generic.Stack`1.Pop` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::Query`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::RayCast` |
| `M:System.Collections.Generic.Stack`1.Push(`0)` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::Query`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::RayCast` |
| `M:System.Delegate.GetInvocationList` | 1 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Contacts.Contact::Update` |
| `M:System.Diagnostics.Stopwatch.#ctor` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Island::.ctor`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::.ctor` |
| `M:System.Diagnostics.Stopwatch.Reset` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Island::Solve`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::Step` |
| `M:System.Diagnostics.Stopwatch.Start` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Island::Solve`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::Step` |
| `M:System.Diagnostics.Stopwatch.Stop` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Island::Solve`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::Step` |
| `M:System.Environment.Exit(System.Int32)` | 2 | `GUI/GameUI.cs:104`, `GUI/Menu.cs:101` |
| `M:System.IndexOutOfRangeException.#ctor` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Common.FixedArray2`1::set_Item`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Common.FixedArray3`1::set_Item`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Common.FixedArray2`1::get_Item`, +1 |
| `M:System.IO.Directory.Exists(System.String)` | 2 | `Level/MapLoader.cs:35`, `Level/SheetLoader.cs:37` |
| `M:System.IO.File.OpenRead(System.String)` | 2 | `Level/MapLoader.cs:39`, `Level/SheetLoader.cs:43` |
| `M:System.IO.File.ReadAllLines(System.String)` | 1 | `Level/Level.cs:121` |
| `M:System.IO.FileStream.Read(System.Byte[],System.Int32,System.Int32)` | 2 | `Level/MapLoader.cs:43`, `Level/SheetLoader.cs:47` |
| `M:System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable{System.Single})` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.DebugViewXNA::DrawPerformanceGraph` |
| `M:System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable{System.Single})` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.DebugViewXNA::DrawPerformanceGraph` |
| `M:System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable{System.Single})` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.DebugViewXNA::DrawPerformanceGraph` |
| `M:System.Single.Parse(System.String)` | 2 | `Level/MapLoader.cs:66`, `Level/SheetLoader.cs:69` |
| `M:System.String.GetEnumerator` | 1 | `Level/Level.cs:125` |
| `M:System.Text.Encoding.GetString(System.Byte[])` | 2 | `Level/MapLoader.cs:44`, `Level/SheetLoader.cs:48` |
| `M:System.Text.RegularExpressions.Regex.Match(System.String,System.String)` | 2 | `Level/MapLoader.cs:53`, `Level/SheetLoader.cs:57` |
| `P:System.CharEnumerator.Current` | 1 | `Level/Level.cs:125` |
| `P:System.Collections.Generic.HashSet`1.Count` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedBodies`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedJoints`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessRemovedBodies`, +1 |
| `P:System.Collections.Generic.HashSet`1.Enumerator.Current` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedBodies`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedJoints`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessRemovedBodies`, +1 |
| `P:System.Collections.Generic.Queue`1.Count` | 1 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Contacts.Contact::Create` |
| `P:System.Collections.Generic.Stack`1.Count` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::Query`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::RayCast` |
| `P:System.Diagnostics.Stopwatch.ElapsedTicks` | 2 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Island::Solve`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::Step` |
| `P:System.IO.FileStream.Length` | 2 | `Level/MapLoader.cs:41`, `Level/SheetLoader.cs:45` |
| `P:System.Text.Encoding.UTF8` | 2 | `Level/MapLoader.cs:44`, `Level/SheetLoader.cs:48` |
| `P:System.Text.RegularExpressions.Capture.Value` | 2 | `Level/MapLoader.cs:53`, `Level/SheetLoader.cs:57` |
| `P:System.Text.RegularExpressions.GroupCollection.Item(System.Int32)` | 2 | `Level/MapLoader.cs:53`, `Level/SheetLoader.cs:57` |
| `P:System.Text.RegularExpressions.Match.Groups` | 2 | `Level/MapLoader.cs:53`, `Level/SheetLoader.cs:57` |
| `T:System.Collections.Generic.HashSet`1` | 12 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Fixture`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Fixture::IsFixtureIgnored`, +9 |
| `T:System.Collections.Generic.HashSet`1.Enumerator` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedBodies`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessAddedJoints`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World::ProcessRemovedBodies`, +1 |
| `T:System.Collections.Generic.Queue`1` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Contacts.Contact::Create`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Contacts.Contact::Destroy`, +1 |
| `T:System.Collections.Generic.Stack`1` | 4 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::.ctor`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Collision.DynamicTree`1::Query`, +1 |
| `T:System.Diagnostics.Stopwatch` | 6 | `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.World`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Island`, `FarseerPhysics MonoGame.dll!FarseerPhysics.Dynamics.Island::.ctor`, +3 |
| `T:System.Environment` | 2 | `GUI/GameUI.cs:104`, `GUI/Menu.cs:101` |
| `T:System.IO.Directory` | 2 | `Level/MapLoader.cs:35`, `Level/SheetLoader.cs:37` |
| `T:System.IO.File` | 3 | `Level/Level.cs:121`, `Level/MapLoader.cs:39`, `Level/SheetLoader.cs:43` |
| `T:System.IO.FileStream` | 2 | `Level/MapLoader.cs:39`, `Level/SheetLoader.cs:43` |
| `T:System.Linq.Enumerable` | 1 | `DebugView MonoGame.dll!FarseerPhysics.DebugView.DebugViewXNA::DrawPerformanceGraph` |
| `T:System.Text.Encoding` | 2 | `Level/MapLoader.cs:44`, `Level/SheetLoader.cs:48` |
| `T:System.Text.RegularExpressions.Regex` | 2 | `Level/MapLoader.cs:53`, `Level/SheetLoader.cs:57` |

## Supported APIs (256)

- `F:Microsoft.Xna.Framework.Graphics.BlendState.AlphaBlend`
- `F:Microsoft.Xna.Framework.Graphics.DepthStencilState.Default`
- `F:Microsoft.Xna.Framework.Graphics.RasterizerState.CullNone`
- `F:Microsoft.Xna.Framework.Graphics.SamplerState.AnisotropicClamp`
- `F:Microsoft.Xna.Framework.Graphics.SamplerState.PointClamp`
- `F:Microsoft.Xna.Framework.Graphics.SpriteEffects.FlipHorizontally`
- `F:Microsoft.Xna.Framework.Graphics.SpriteEffects.None`
- `F:Microsoft.Xna.Framework.Graphics.SpriteSortMode.Deferred`
- `F:Microsoft.Xna.Framework.Input.ButtonState.Pressed`
- `F:Microsoft.Xna.Framework.Input.Keys.Down`
- `F:Microsoft.Xna.Framework.Input.Keys.Enter`
- `F:Microsoft.Xna.Framework.Input.Keys.Escape`
- `F:Microsoft.Xna.Framework.Input.Keys.Left`
- `F:Microsoft.Xna.Framework.Input.Keys.Right`
- `F:Microsoft.Xna.Framework.Input.Keys.Space`
- `F:Microsoft.Xna.Framework.Input.Keys.Up`
- `F:Microsoft.Xna.Framework.MathHelper.TwoPi`
- `F:Microsoft.Xna.Framework.PlayerIndex.One`
- `F:Microsoft.Xna.Framework.Point.Y`
- `F:Microsoft.Xna.Framework.Rectangle.Height`
- `F:Microsoft.Xna.Framework.Rectangle.Width`
- `F:Microsoft.Xna.Framework.Rectangle.X`
- `F:Microsoft.Xna.Framework.Rectangle.Y`
- `F:Microsoft.Xna.Framework.Vector2.X`
- `F:Microsoft.Xna.Framework.Vector2.Y`
- `F:System.String.Empty`
- `M:Microsoft.Xna.Framework.Audio.SoundEffect.Play`
- `M:Microsoft.Xna.Framework.Color.#ctor(System.Single,System.Single,System.Single)`
- `M:Microsoft.Xna.Framework.Color.op_Multiply(Microsoft.Xna.Framework.Color,System.Single)`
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
- `M:Microsoft.Xna.Framework.Graphics.GraphicsResource.Dispose`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.#ctor(Microsoft.Xna.Framework.Graphics.GraphicsDevice)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Begin(Microsoft.Xna.Framework.Graphics.SpriteSortMode,Microsoft.Xna.Framework.Graphics.BlendState,Microsoft.Xna.Framework.Graphics.SamplerState,Microsoft.Xna.Framework.Graphics.DepthStencilState,Microsoft.Xna.Framework.Graphics.RasterizerState,Microsoft.Xna.Framework.Graphics.Effect,System.Nullable{Microsoft.Xna.Framework.Matrix})`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Draw(Microsoft.Xna.Framework.Graphics.Texture2D,Microsoft.Xna.Framework.Rectangle,Microsoft.Xna.Framework.Color)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Draw(Microsoft.Xna.Framework.Graphics.Texture2D,Microsoft.Xna.Framework.Rectangle,System.Nullable{Microsoft.Xna.Framework.Rectangle},Microsoft.Xna.Framework.Color,System.Single,Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Graphics.SpriteEffects,System.Single)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Draw(Microsoft.Xna.Framework.Graphics.Texture2D,Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Color)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Draw(Microsoft.Xna.Framework.Graphics.Texture2D,Microsoft.Xna.Framework.Vector2,System.Nullable{Microsoft.Xna.Framework.Rectangle},Microsoft.Xna.Framework.Color,System.Single,Microsoft.Xna.Framework.Vector2,System.Single,Microsoft.Xna.Framework.Graphics.SpriteEffects,System.Single)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.Draw(Microsoft.Xna.Framework.Graphics.Texture2D,Microsoft.Xna.Framework.Vector2,System.Nullable{Microsoft.Xna.Framework.Rectangle},Microsoft.Xna.Framework.Color)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.DrawString(Microsoft.Xna.Framework.Graphics.SpriteFont,System.String,Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Color)`
- `M:Microsoft.Xna.Framework.Graphics.SpriteBatch.End`
- `M:Microsoft.Xna.Framework.Graphics.SpriteFont.MeasureString(System.String)`
- `M:Microsoft.Xna.Framework.GraphicsDeviceManager.#ctor(Microsoft.Xna.Framework.Game)`
- `M:Microsoft.Xna.Framework.Input.GamePad.GetState(Microsoft.Xna.Framework.PlayerIndex)`
- `M:Microsoft.Xna.Framework.Input.Keyboard.GetState`
- `M:Microsoft.Xna.Framework.Input.KeyboardState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys)`
- `M:Microsoft.Xna.Framework.Input.KeyboardState.IsKeyUp(Microsoft.Xna.Framework.Input.Keys)`
- `M:Microsoft.Xna.Framework.MathHelper.Clamp(System.Int32,System.Int32,System.Int32)`
- `M:Microsoft.Xna.Framework.MathHelper.Clamp(System.Single,System.Single,System.Single)`
- `M:Microsoft.Xna.Framework.Matrix.CreateOrthographicOffCenter(System.Single,System.Single,System.Single,System.Single,System.Single,System.Single)`
- `M:Microsoft.Xna.Framework.Matrix.CreateScale(System.Single)`
- `M:Microsoft.Xna.Framework.Matrix.CreateTranslation(System.Single,System.Single,System.Single)`
- `M:Microsoft.Xna.Framework.Matrix.op_Multiply(Microsoft.Xna.Framework.Matrix,Microsoft.Xna.Framework.Matrix)`
- `M:Microsoft.Xna.Framework.Media.MediaPlayer.Play(Microsoft.Xna.Framework.Media.Song)`
- `M:Microsoft.Xna.Framework.Rectangle.#ctor(System.Int32,System.Int32,System.Int32,System.Int32)`
- `M:Microsoft.Xna.Framework.Rectangle.Intersects(Microsoft.Xna.Framework.Rectangle)`
- `M:Microsoft.Xna.Framework.Vector2.#ctor(System.Single,System.Single)`
- `M:Microsoft.Xna.Framework.Vector2.DistanceSquared(Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector2.Dot(Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector2.Dot(Microsoft.Xna.Framework.Vector2@,Microsoft.Xna.Framework.Vector2@,System.Single@)`
- `M:Microsoft.Xna.Framework.Vector2.Length`
- `M:Microsoft.Xna.Framework.Vector2.LengthSquared`
- `M:Microsoft.Xna.Framework.Vector2.Max(Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector2.Max(Microsoft.Xna.Framework.Vector2@,Microsoft.Xna.Framework.Vector2@,Microsoft.Xna.Framework.Vector2@)`
- `M:Microsoft.Xna.Framework.Vector2.Min(Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector2.Min(Microsoft.Xna.Framework.Vector2@,Microsoft.Xna.Framework.Vector2@,Microsoft.Xna.Framework.Vector2@)`
- `M:Microsoft.Xna.Framework.Vector2.Normalize`
- `M:Microsoft.Xna.Framework.Vector2.Normalize(Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector2.op_Addition(Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector2.op_Inequality(Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector2.op_Multiply(Microsoft.Xna.Framework.Vector2,System.Single)`
- `M:Microsoft.Xna.Framework.Vector2.op_Multiply(System.Single,Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector2.op_Subtraction(Microsoft.Xna.Framework.Vector2,Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector2.op_UnaryNegation(Microsoft.Xna.Framework.Vector2)`
- `M:Microsoft.Xna.Framework.Vector3.#ctor(Microsoft.Xna.Framework.Vector2,System.Single)`
- `M:System.Action`2.Invoke(`0,`1)`
- `M:System.ArgumentNullException.#ctor(System.String)`
- `M:System.ArgumentOutOfRangeException.#ctor(System.String,System.String)`
- `M:System.Boolean.ToString`
- `M:System.Collections.Generic.List`1.#ctor`
- `M:System.Collections.Generic.List`1.#ctor(System.Int32)`
- `M:System.Collections.Generic.List`1.Add(`0)`
- `M:System.Collections.Generic.List`1.AddRange(System.Collections.Generic.IEnumerable{`0})`
- `M:System.Collections.Generic.List`1.Clear`
- `M:System.Collections.Generic.List`1.Contains(`0)`
- `M:System.Collections.Generic.List`1.Enumerator.MoveNext`
- `M:System.Collections.Generic.List`1.GetEnumerator`
- `M:System.Collections.Generic.List`1.Remove(`0)`
- `M:System.Collections.Generic.List`1.RemoveAt(System.Int32)`
- `M:System.Collections.Generic.List`1.Reverse`
- `M:System.Collections.IEnumerable.GetEnumerator`
- `M:System.Collections.IEnumerator.MoveNext`
- `M:System.Console.WriteLine(System.String)`
- `M:System.Delegate.Combine(System.Delegate,System.Delegate)`
- `M:System.Delegate.Remove(System.Delegate,System.Delegate)`
- `M:System.Exception.#ctor`
- `M:System.Exception.#ctor(System.String)`
- `M:System.Func`2.#ctor(System.Object,System.IntPtr)`
- `M:System.Func`2.Invoke(`0)`
- `M:System.Func`3.#ctor(System.Object,System.IntPtr)`
- `M:System.Func`3.Invoke(`0,`1)`
- `M:System.Func`5.Invoke(`0,`1,`2,`3)`
- `M:System.GC.SuppressFinalize(System.Object)`
- `M:System.IDisposable.Dispose`
- `M:System.Int32.ToString`
- `M:System.InvalidOperationException.#ctor(System.String)`
- `M:System.Math.Abs(System.Single)`
- `M:System.Math.Acos(System.Double)`
- `M:System.Math.Asin(System.Double)`
- `M:System.Math.Cos(System.Double)`
- `M:System.Math.Floor(System.Double)`
- `M:System.Math.Max(System.Int32,System.Int32)`
- `M:System.Math.Max(System.Single,System.Single)`
- `M:System.Math.Min(System.Int32,System.Int32)`
- `M:System.Math.Min(System.Single,System.Single)`
- `M:System.Math.Pow(System.Double,System.Double)`
- `M:System.Math.Sin(System.Double)`
- `M:System.Math.Sqrt(System.Double)`
- `M:System.NotSupportedException.#ctor(System.String)`
- `M:System.Object.#ctor`
- `M:System.Object.ToString`
- `M:System.Single.ToString`
- `M:System.String.Contains(System.String)`
- `M:System.String.Format(System.String,System.Object)`
- `M:System.String.Format(System.String,System.Object[])`
- `M:System.String.Replace(System.String,System.String)`
- `M:System.String.Split(System.Char,System.StringSplitOptions)`
- `M:System.String.ToString`
- `M:System.Text.StringBuilder.#ctor`
- `M:System.Text.StringBuilder.Append(System.String)`
- `M:System.Text.StringBuilder.AppendLine(System.String)`
- `M:System.Text.StringBuilder.Clear`
- `P:Microsoft.Xna.Framework.Color.Blue`
- `P:Microsoft.Xna.Framework.Color.DarkGray`
- `P:Microsoft.Xna.Framework.Color.Green`
- `P:Microsoft.Xna.Framework.Color.LightBlue`
- `P:Microsoft.Xna.Framework.Color.LightGreen`
- `P:Microsoft.Xna.Framework.Color.OrangeRed`
- `P:Microsoft.Xna.Framework.Color.Pink`
- `P:Microsoft.Xna.Framework.Color.Red`
- `P:Microsoft.Xna.Framework.Color.Transparent`
- `P:Microsoft.Xna.Framework.Color.TransparentBlack`
- `P:Microsoft.Xna.Framework.Color.Violet`
- `P:Microsoft.Xna.Framework.Color.White`
- `P:Microsoft.Xna.Framework.Color.WhiteSmoke`
- `P:Microsoft.Xna.Framework.Content.ContentManager.RootDirectory`
- `P:Microsoft.Xna.Framework.Game.Content`
- `P:Microsoft.Xna.Framework.Game.GraphicsDevice`
- `P:Microsoft.Xna.Framework.Game.Window`
- `P:Microsoft.Xna.Framework.GameTime.ElapsedGameTime`
- `P:Microsoft.Xna.Framework.GameWindow.Title`
- `P:Microsoft.Xna.Framework.Graphics.GraphicsDevice.Viewport`
- `P:Microsoft.Xna.Framework.Graphics.Texture2D.Height`
- `P:Microsoft.Xna.Framework.Graphics.Texture2D.Width`
- `P:Microsoft.Xna.Framework.Graphics.Viewport.Bounds`
- `P:Microsoft.Xna.Framework.Graphics.Viewport.Height`
- `P:Microsoft.Xna.Framework.Graphics.Viewport.Width`
- `P:Microsoft.Xna.Framework.GraphicsDeviceManager.GraphicsDevice`
- `P:Microsoft.Xna.Framework.GraphicsDeviceManager.IsFullScreen`
- `P:Microsoft.Xna.Framework.GraphicsDeviceManager.PreferredBackBufferHeight`
- `P:Microsoft.Xna.Framework.GraphicsDeviceManager.PreferredBackBufferWidth`
- `P:Microsoft.Xna.Framework.Input.GamePadButtons.Back`
- `P:Microsoft.Xna.Framework.Input.GamePadState.Buttons`
- `P:Microsoft.Xna.Framework.Matrix.Identity`
- `P:Microsoft.Xna.Framework.Media.MediaPlayer.IsRepeating`
- `P:Microsoft.Xna.Framework.Rectangle.Bottom`
- `P:Microsoft.Xna.Framework.Rectangle.Center`
- `P:Microsoft.Xna.Framework.Rectangle.Left`
- `P:Microsoft.Xna.Framework.Rectangle.Right`
- `P:Microsoft.Xna.Framework.Rectangle.Top`
- `P:Microsoft.Xna.Framework.Vector2.UnitX`
- `P:Microsoft.Xna.Framework.Vector2.Zero`
- `P:System.Array.Length`
- `P:System.Collections.Generic.List`1.Count`
- `P:System.Collections.Generic.List`1.Enumerator.Current`
- `P:System.Collections.Generic.List`1.Item(System.Int32)`
- `P:System.Collections.IEnumerator.Current`
- `P:System.TimeSpan.TotalSeconds`
- `T:Microsoft.Xna.Framework.Audio.SoundEffect`
- `T:Microsoft.Xna.Framework.BoundingBox`
- `T:Microsoft.Xna.Framework.Color`
- `T:Microsoft.Xna.Framework.Content.ContentManager`
- `T:Microsoft.Xna.Framework.Game`
- `T:Microsoft.Xna.Framework.GameTime`
- `T:Microsoft.Xna.Framework.Graphics.BlendState`
- `T:Microsoft.Xna.Framework.Graphics.DepthStencilState`
- `T:Microsoft.Xna.Framework.Graphics.Effect`
- `T:Microsoft.Xna.Framework.Graphics.GraphicsDevice`
- `T:Microsoft.Xna.Framework.Graphics.GraphicsResource`
- `T:Microsoft.Xna.Framework.Graphics.RasterizerState`
- `T:Microsoft.Xna.Framework.Graphics.SamplerState`
- `T:Microsoft.Xna.Framework.Graphics.SpriteBatch`
- `T:Microsoft.Xna.Framework.Graphics.SpriteEffects`
- `T:Microsoft.Xna.Framework.Graphics.SpriteFont`
- `T:Microsoft.Xna.Framework.Graphics.SpriteSortMode`
- `T:Microsoft.Xna.Framework.Graphics.Texture2D`
- `T:Microsoft.Xna.Framework.Graphics.Viewport`
- `T:Microsoft.Xna.Framework.GraphicsDeviceManager`
- `T:Microsoft.Xna.Framework.Input.ButtonState`
- `T:Microsoft.Xna.Framework.Input.GamePad`
- `T:Microsoft.Xna.Framework.Input.Keyboard`
- `T:Microsoft.Xna.Framework.Input.KeyboardState`
- `T:Microsoft.Xna.Framework.Input.Keys`
- `T:Microsoft.Xna.Framework.MathHelper`
- `T:Microsoft.Xna.Framework.Matrix`
- `T:Microsoft.Xna.Framework.Media.MediaPlayer`
- `T:Microsoft.Xna.Framework.Media.Song`
- `T:Microsoft.Xna.Framework.PlayerIndex`
- `T:Microsoft.Xna.Framework.Point`
- `T:Microsoft.Xna.Framework.Rectangle`
- `T:Microsoft.Xna.Framework.Vector2`
- `T:Microsoft.Xna.Framework.Vector3`
- `T:System.Action`2`
- `T:System.ArgumentNullException`
- `T:System.ArgumentOutOfRangeException`
- `T:System.Array`
- `T:System.Boolean`
- `T:System.Byte`
- `T:System.Char`
- `T:System.Collections.Generic.Dictionary`2`
- `T:System.Collections.Generic.IEnumerable`1`
- `T:System.Collections.Generic.List`1`
- `T:System.Collections.Generic.List`1.Enumerator`
- `T:System.Console`
- `T:System.Delegate`
- `T:System.Double`
- `T:System.Exception`
- `T:System.Func`2`
- `T:System.Func`3`
- `T:System.Func`5`
- `T:System.GC`
- `T:System.IDisposable`
- `T:System.IEquatable`1`
- `T:System.IndexOutOfRangeException`
- `T:System.Int16`
- `T:System.Int32`
- `T:System.IntPtr`
- `T:System.InvalidOperationException`
- `T:System.Math`
- `T:System.MulticastDelegate`
- `T:System.NotSupportedException`
- `T:System.Nullable`1`
- `T:System.Object`
- `T:System.Single`
- `T:System.String`
- `T:System.Text.StringBuilder`
- `T:System.ValueType`
- `T:System.Void`

