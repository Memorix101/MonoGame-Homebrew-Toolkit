# API scan summary

Manifest: 2448 entries.

| Game | Lines | Verdict | Missing XNA | Missing BCL | Compile errors |
|---|---|---|---|---|---|
| [platformer-sample](platformer-sample.md) | 2228 | runs | 0 | 0 | 0 |
| [space-invaders](space-invaders.md) | 706 | runs | 0 | 0 | 0 |
| [2d-platformer](2d-platformer.md) | 2599 | blocked (System.Linq) | 24 | 57 | 0 |

## Missing XNA APIs over all games (24)

| API | Games | Uses |
|---|---|---|
| `T:Microsoft.Xna.Framework.Graphics.VertexPositionColor` | 1 (2d-platformer) | 5 |
| `T:Microsoft.Xna.Framework.Graphics.BasicEffect` | 1 (2d-platformer) | 3 |
| `M:Microsoft.Xna.Framework.Graphics.GraphicsDevice.DrawUserPrimitives``1(Microsoft.Xna.Framework.Graphics.PrimitiveType,``0[],System.Int32,System.Int32)` | 1 (2d-platformer) | 2 |
| `P:Microsoft.Xna.Framework.Graphics.GraphicsDevice.SamplerStates` | 1 (2d-platformer) | 2 |
| `P:Microsoft.Xna.Framework.Graphics.SamplerStateCollection.Item(System.Int32)` | 1 (2d-platformer) | 2 |
| `T:Microsoft.Xna.Framework.Graphics.SamplerStateCollection` | 1 (2d-platformer) | 2 |
| `F:Microsoft.Xna.Framework.Graphics.VertexPositionColor.Color` | 1 (2d-platformer) | 1 |
| `F:Microsoft.Xna.Framework.Graphics.VertexPositionColor.Position` | 1 (2d-platformer) | 1 |
| `M:Microsoft.Xna.Framework.Graphics.BasicEffect.#ctor(Microsoft.Xna.Framework.Graphics.GraphicsDevice)` | 1 (2d-platformer) | 1 |
| `M:Microsoft.Xna.Framework.Graphics.EffectPass.Apply` | 1 (2d-platformer) | 1 |
| `M:Microsoft.Xna.Framework.Graphics.Texture2D.#ctor(Microsoft.Xna.Framework.Graphics.GraphicsDevice,System.Int32,System.Int32)` | 1 (2d-platformer) | 1 |
| `M:Microsoft.Xna.Framework.Graphics.Texture2D.SetData``1(``0[])` | 1 (2d-platformer) | 1 |
| `P:Microsoft.Xna.Framework.Graphics.BasicEffect.Projection` | 1 (2d-platformer) | 1 |
| `P:Microsoft.Xna.Framework.Graphics.BasicEffect.VertexColorEnabled` | 1 (2d-platformer) | 1 |
| `P:Microsoft.Xna.Framework.Graphics.BasicEffect.View` | 1 (2d-platformer) | 1 |
| `P:Microsoft.Xna.Framework.Graphics.Effect.CurrentTechnique` | 1 (2d-platformer) | 1 |
| `P:Microsoft.Xna.Framework.Graphics.EffectPassCollection.Item(System.Int32)` | 1 (2d-platformer) | 1 |
| `P:Microsoft.Xna.Framework.Graphics.EffectTechnique.Passes` | 1 (2d-platformer) | 1 |
| `P:Microsoft.Xna.Framework.Graphics.GraphicsDevice.DepthStencilState` | 1 (2d-platformer) | 1 |
| `P:Microsoft.Xna.Framework.Graphics.GraphicsDevice.RasterizerState` | 1 (2d-platformer) | 1 |
| `T:Microsoft.Xna.Framework.Graphics.EffectPass` | 1 (2d-platformer) | 1 |
| `T:Microsoft.Xna.Framework.Graphics.EffectPassCollection` | 1 (2d-platformer) | 1 |
| `T:Microsoft.Xna.Framework.Graphics.EffectTechnique` | 1 (2d-platformer) | 1 |
| `T:Microsoft.Xna.Framework.Graphics.PrimitiveType` | 1 (2d-platformer) | 1 |

## Missing BCL APIs over all games (57)

| API | Games | Uses |
|---|---|---|
| `T:System.Collections.Generic.HashSet`1` | 1 (2d-platformer) | 12 |
| `T:System.Diagnostics.Stopwatch` | 1 (2d-platformer) | 6 |
| `M:System.Collections.Generic.HashSet`1.Clear` | 1 (2d-platformer) | 4 |
| `M:System.Collections.Generic.HashSet`1.Contains(`0)` | 1 (2d-platformer) | 4 |
| `M:System.Collections.Generic.HashSet`1.Enumerator.MoveNext` | 1 (2d-platformer) | 4 |
| `M:System.Collections.Generic.HashSet`1.GetEnumerator` | 1 (2d-platformer) | 4 |
| `M:System.IndexOutOfRangeException.#ctor` | 1 (2d-platformer) | 4 |
| `P:System.Collections.Generic.HashSet`1.Count` | 1 (2d-platformer) | 4 |
| `P:System.Collections.Generic.HashSet`1.Enumerator.Current` | 1 (2d-platformer) | 4 |
| `T:System.Collections.Generic.HashSet`1.Enumerator` | 1 (2d-platformer) | 4 |
| `T:System.Collections.Generic.Queue`1` | 1 (2d-platformer) | 4 |
| `T:System.Collections.Generic.Stack`1` | 1 (2d-platformer) | 4 |
| `M:System.Array.Copy(System.Array,System.Array,System.Int32)` | 1 (2d-platformer) | 3 |
| `M:System.Collections.Generic.HashSet`1.Add(`0)` | 1 (2d-platformer) | 3 |
| `T:System.IO.File` | 1 (2d-platformer) | 3 |
| `M:System.Collections.Generic.HashSet`1.#ctor` | 1 (2d-platformer) | 2 |
| `M:System.Collections.Generic.Stack`1.Clear` | 1 (2d-platformer) | 2 |
| `M:System.Collections.Generic.Stack`1.Pop` | 1 (2d-platformer) | 2 |
| `M:System.Collections.Generic.Stack`1.Push(`0)` | 1 (2d-platformer) | 2 |
| `M:System.Diagnostics.Stopwatch.#ctor` | 1 (2d-platformer) | 2 |
| `M:System.Diagnostics.Stopwatch.Reset` | 1 (2d-platformer) | 2 |
| `M:System.Diagnostics.Stopwatch.Start` | 1 (2d-platformer) | 2 |
| `M:System.Diagnostics.Stopwatch.Stop` | 1 (2d-platformer) | 2 |
| `M:System.Environment.Exit(System.Int32)` | 1 (2d-platformer) | 2 |
| `M:System.IO.Directory.Exists(System.String)` | 1 (2d-platformer) | 2 |
| `M:System.IO.File.OpenRead(System.String)` | 1 (2d-platformer) | 2 |
| `M:System.IO.FileStream.Read(System.Byte[],System.Int32,System.Int32)` | 1 (2d-platformer) | 2 |
| `M:System.Single.Parse(System.String)` | 1 (2d-platformer) | 2 |
| `M:System.Text.Encoding.GetString(System.Byte[])` | 1 (2d-platformer) | 2 |
| `M:System.Text.RegularExpressions.Regex.Match(System.String,System.String)` | 1 (2d-platformer) | 2 |
| `P:System.Collections.Generic.Stack`1.Count` | 1 (2d-platformer) | 2 |
| `P:System.Diagnostics.Stopwatch.ElapsedTicks` | 1 (2d-platformer) | 2 |
| `P:System.IO.FileStream.Length` | 1 (2d-platformer) | 2 |
| `P:System.Text.Encoding.UTF8` | 1 (2d-platformer) | 2 |
| `P:System.Text.RegularExpressions.Capture.Value` | 1 (2d-platformer) | 2 |
| `P:System.Text.RegularExpressions.GroupCollection.Item(System.Int32)` | 1 (2d-platformer) | 2 |
| `P:System.Text.RegularExpressions.Match.Groups` | 1 (2d-platformer) | 2 |
| `T:System.Environment` | 1 (2d-platformer) | 2 |
| `T:System.IO.Directory` | 1 (2d-platformer) | 2 |
| `T:System.IO.FileStream` | 1 (2d-platformer) | 2 |
| `T:System.Text.Encoding` | 1 (2d-platformer) | 2 |
| `T:System.Text.RegularExpressions.Regex` | 1 (2d-platformer) | 2 |
| `M:System.Array.Sort``1(``0[],System.Int32,System.Int32)` | 1 (2d-platformer) | 1 |
| `M:System.CharEnumerator.MoveNext` | 1 (2d-platformer) | 1 |
| `M:System.Collections.Generic.Queue`1.#ctor(System.Int32)` | 1 (2d-platformer) | 1 |
| `M:System.Collections.Generic.Queue`1.Dequeue` | 1 (2d-platformer) | 1 |
| `M:System.Collections.Generic.Queue`1.Enqueue(`0)` | 1 (2d-platformer) | 1 |
| `M:System.Collections.Generic.Stack`1.#ctor(System.Int32)` | 1 (2d-platformer) | 1 |
| `M:System.Delegate.GetInvocationList` | 1 (2d-platformer) | 1 |
| `M:System.IO.File.ReadAllLines(System.String)` | 1 (2d-platformer) | 1 |
| `M:System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable{System.Single})` | 1 (2d-platformer) | 1 |
| `M:System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable{System.Single})` | 1 (2d-platformer) | 1 |
| `M:System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable{System.Single})` | 1 (2d-platformer) | 1 |
| `M:System.String.GetEnumerator` | 1 (2d-platformer) | 1 |
| `P:System.CharEnumerator.Current` | 1 (2d-platformer) | 1 |
| `P:System.Collections.Generic.Queue`1.Count` | 1 (2d-platformer) | 1 |
| `T:System.Linq.Enumerable` | 1 (2d-platformer) | 1 |

## Features over all games

| Feature | Blocking | Games | Uses |
|---|---|---|---|
| System.Linq | yes | 2d-platformer | 4 |

