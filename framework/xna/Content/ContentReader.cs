// ContentReader, ContentTypeReader and the built-in readers (MonoGame 3.5 API): objects in
// XNB form, as MonoGame's ContentCompiler writes them. xnapipe compiles content that is not a
// texture, font, sound, song or plain model this way (a model's Tag, the output of a game's own
// processor) and stores the XNB in the package (docs/package-format.md).
//
// An XNB lists the readers its objects need by name. Without reflection the names cannot be
// turned into types at run time: mgrtlink writes a factory (Mgrt.ContentReaders, made from the
// reader names xnapipe found in the game's content) that creates them, including readers for the
// game's own types serialized reflectively ([ContentSerializer]), and sets
// ContentTypeReaderManager.Factory before the game starts.
//
// ReadObject<T>() reads a type id and the object (0: null); ReadRawObject<T>() reads a value
// without id with the XNB's reader for T: what MonoGame writes for values of value types.

using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework.Graphics;

namespace Microsoft.Xna.Framework.Content
{
    public abstract class ContentTypeReader
    {
        private readonly Type _targetType;

        protected ContentTypeReader(Type targetType) { _targetType = targetType; }

        public Type TargetType { get { return _targetType; } }
        public virtual int TypeVersion { get { return 0; } }
        public virtual bool CanDeserializeIntoExistingObject { get { return false; } }

        protected internal virtual void Initialize(ContentTypeReaderManager manager) { }

        protected internal abstract object Read(ContentReader input, object existingInstance);
    }

    public abstract class ContentTypeReader<T> : ContentTypeReader
    {
        protected ContentTypeReader() : base(typeof(T)) { }

        protected internal override object Read(ContentReader input, object existingInstance)
        {
            return existingInstance == null ? Read(input, default(T)) : Read(input, (T)existingInstance);
        }

        protected internal abstract T Read(ContentReader input, T existingInstance);
    }

    // Made by mgrtlink (Mgrt.ContentReaders): the readers of the game's content, by XNB name.
    public abstract class MgrtContentReaderFactory
    {
        // name without assembly qualifiers, e.g. "Microsoft.Xna.Framework.Content.ListReader`1[[Microsoft.Xna.Framework.Matrix]]"
        public abstract ContentTypeReader Create(string name);
    }

    public sealed class ContentTypeReaderManager
    {
        public static MgrtContentReaderFactory Factory;

        // "A.B`1[[C.D, Asm, Version=..., Culture=..., PublicKeyToken=...]], Asm" -> "A.B`1[[C.D]]"
        internal static string Normalize(string name)
        {
            var sb = new System.Text.StringBuilder();
            int depth = 0;
            bool skip = false;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '[') { depth++; skip = false; sb.Append(c); continue; }
                if (c == ']') { depth--; skip = false; sb.Append(c); continue; }
                if (c == ',' && !skip)
                {
                    // a comma between type arguments ("],[") stays; one before an assembly name starts skipping
                    if (i > 0 && name[i - 1] == ']' && i + 1 < name.Length && name[i + 1] == '[') { sb.Append(c); continue; }
                    skip = true;
                    continue;
                }
                if (!skip) sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        internal static ContentTypeReader Create(string xnbName)
        {
            string name = Normalize(xnbName);
            ContentTypeReader reader = Factory != null ? Factory.Create(name) : null;
            if (reader == null) throw new ContentLoadException("No content type reader for " + name);
            return reader;
        }
    }

    public sealed class ContentReader : BinaryReader
    {
        private readonly ContentManager _manager;
        private readonly string _assetName;
        private ContentTypeReader[] _readers;
        private List<Action<object>>[] _sharedFixups;

        internal ContentReader(ContentManager manager, Stream stream, string assetName) : base(stream)
        {
            _manager = manager;
            _assetName = assetName;
        }

        public ContentManager ContentManager { get { return _manager; } }
        public string AssetName { get { return _assetName; } }

        // An XNB file (uncompressed): header, readers, shared resource count, the object, the
        // shared resources.
        internal object ReadAsset()
        {
            if (ReadByte() != 'X' || ReadByte() != 'N' || ReadByte() != 'B')
                throw new ContentLoadException("Asset " + _assetName + " is not an XNB");
            ReadByte();   // platform
            int version = ReadByte();
            int flags = ReadByte();
            if (version != 5 && version != 4) throw new ContentLoadException("XNB version " + version);
            if ((flags & 0xC0) != 0) throw new ContentLoadException("compressed XNB (xnapipe writes them uncompressed)");
            ReadInt32();  // size
            int count = Read7BitEncodedInt();
            _readers = new ContentTypeReader[count];
            for (int i = 0; i < count; i++)
            {
                string name = ReadString();
                ReadInt32();   // version
                _readers[i] = ContentTypeReaderManager.Create(name);
            }
            int shared = Read7BitEncodedInt();
            _sharedFixups = new List<Action<object>>[shared];
            object result = ReadObject<object>();
            for (int i = 0; i < shared; i++)
            {
                object value = ReadObject<object>();
                var fixups = _sharedFixups[i];
                if (fixups != null)
                    for (int k = 0; k < fixups.Count; k++) fixups[k](value);
            }
            return result;
        }

        private ContentTypeReader ReaderFor(Type type)
        {
            for (int i = 0; i < _readers.Length; i++)
                if (_readers[i].TargetType.Equals((object)type)) return _readers[i];   // typeof makes a new Type each time
            throw new ContentLoadException("No reader in " + _assetName + " for a value of a type it holds");
        }

        public T ReadObject<T>() { return ReadObject<T>(default(T)); }

        public T ReadObject<T>(T existingInstance)
        {
            int id = Read7BitEncodedInt();
            if (id == 0) return default(T);
            if (id > _readers.Length) throw new ContentLoadException("Bad type id in " + _assetName);
            var reader = _readers[id - 1];
            object existing = existingInstance;
            return (T)reader.Read(this, existing);
        }

        public T ReadObject<T>(ContentTypeReader typeReader) { return ReadObject<T>(typeReader, default(T)); }

        public T ReadObject<T>(ContentTypeReader typeReader, T existingInstance)
        {
            if (typeReader == null) return ReadObject<T>(existingInstance);
            object existing = existingInstance;
            return (T)typeReader.Read(this, existing);
        }

        public T ReadRawObject<T>() { return ReadRawObject<T>(default(T)); }

        public T ReadRawObject<T>(T existingInstance)
        {
            object existing = existingInstance;
            return (T)ReaderFor(typeof(T)).Read(this, existing);
        }

        public T ReadRawObject<T>(ContentTypeReader typeReader) { return ReadRawObject<T>(typeReader, default(T)); }

        public T ReadRawObject<T>(ContentTypeReader typeReader, T existingInstance)
        {
            object existing = existingInstance;
            return (T)typeReader.Read(this, existing);
        }

        public void ReadSharedResource<T>(Action<T> fixup)
        {
            int index = Read7BitEncodedInt();
            if (index == 0) return;
            if (_sharedFixups[index - 1] == null) _sharedFixups[index - 1] = new List<Action<object>>();
            _sharedFixups[index - 1].Add(value => fixup((T)value));
        }

        // The name is relative to this asset's directory, as MonoGame's writer stores it.
        public T ReadExternalReference<T>()
        {
            string name = ReadString();
            if (string.IsNullOrEmpty(name)) return default(T);
            return _manager.Load<T>(ResolveRelative(_assetName, name));
        }

        internal static string ResolveRelative(string assetName, string relative)
        {
            var parts = new List<string>();
            string a = assetName.Replace('\\', '/');
            int slash = a.LastIndexOf('/');
            if (slash > 0)
                foreach (var p in a.Substring(0, slash).Split('/')) parts.Add(p);
            foreach (var p in relative.Replace('\\', '/').Split('/'))
            {
                if (p.Length == 0 || p == ".") continue;
                if (p == ".." && parts.Count > 0) parts.RemoveAt(parts.Count - 1);
                else if (p != "..") parts.Add(p);
            }
            return string.Join("/", parts.ToArray());
        }

        public Color ReadColor()
        {
            var c = new Color();
            c.R = ReadByte(); c.G = ReadByte(); c.B = ReadByte(); c.A = ReadByte();
            return c;
        }

        public Vector2 ReadVector2() { float x = ReadSingle(); return new Vector2(x, ReadSingle()); }

        public Vector3 ReadVector3()
        {
            float x = ReadSingle(), y = ReadSingle();
            return new Vector3(x, y, ReadSingle());
        }

        public Vector4 ReadVector4()
        {
            float x = ReadSingle(), y = ReadSingle(), z = ReadSingle();
            return new Vector4(x, y, z, ReadSingle());
        }

        public Quaternion ReadQuaternion()
        {
            float x = ReadSingle(), y = ReadSingle(), z = ReadSingle();
            return new Quaternion(x, y, z, ReadSingle());
        }

        public Matrix ReadMatrix()
        {
            var m = new Matrix();
            m.M11 = ReadSingle(); m.M12 = ReadSingle(); m.M13 = ReadSingle(); m.M14 = ReadSingle();
            m.M21 = ReadSingle(); m.M22 = ReadSingle(); m.M23 = ReadSingle(); m.M24 = ReadSingle();
            m.M31 = ReadSingle(); m.M32 = ReadSingle(); m.M33 = ReadSingle(); m.M34 = ReadSingle();
            m.M41 = ReadSingle(); m.M42 = ReadSingle(); m.M43 = ReadSingle(); m.M44 = ReadSingle();
            return m;
        }

        public BoundingSphere ReadBoundingSphere()
        {
            var center = ReadVector3();
            return new BoundingSphere(center, ReadSingle());
        }
    }

    // --- the built-in readers MonoGame's writers name ---------------------------------------

    public sealed class BooleanReader : ContentTypeReader<bool> { protected internal override bool Read(ContentReader input, bool e) { return input.ReadBoolean(); } }
    public sealed class ByteReader : ContentTypeReader<byte> { protected internal override byte Read(ContentReader input, byte e) { return input.ReadByte(); } }
    public sealed class SByteReader : ContentTypeReader<sbyte> { protected internal override sbyte Read(ContentReader input, sbyte e) { return input.ReadSByte(); } }
    public sealed class CharReader : ContentTypeReader<char> { protected internal override char Read(ContentReader input, char e) { return input.ReadChar(); } }
    public sealed class Int16Reader : ContentTypeReader<short> { protected internal override short Read(ContentReader input, short e) { return input.ReadInt16(); } }
    public sealed class UInt16Reader : ContentTypeReader<ushort> { protected internal override ushort Read(ContentReader input, ushort e) { return input.ReadUInt16(); } }
    public sealed class Int32Reader : ContentTypeReader<int> { protected internal override int Read(ContentReader input, int e) { return input.ReadInt32(); } }
    public sealed class UInt32Reader : ContentTypeReader<uint> { protected internal override uint Read(ContentReader input, uint e) { return input.ReadUInt32(); } }
    public sealed class Int64Reader : ContentTypeReader<long> { protected internal override long Read(ContentReader input, long e) { return input.ReadInt64(); } }
    public sealed class UInt64Reader : ContentTypeReader<ulong> { protected internal override ulong Read(ContentReader input, ulong e) { return input.ReadUInt64(); } }
    public sealed class SingleReader : ContentTypeReader<float> { protected internal override float Read(ContentReader input, float e) { return input.ReadSingle(); } }
    public sealed class DoubleReader : ContentTypeReader<double> { protected internal override double Read(ContentReader input, double e) { return input.ReadDouble(); } }
    public sealed class StringReader : ContentTypeReader<string> { protected internal override string Read(ContentReader input, string e) { return input.ReadString(); } }
    public sealed class TimeSpanReader : ContentTypeReader<TimeSpan> { protected internal override TimeSpan Read(ContentReader input, TimeSpan e) { return new TimeSpan(input.ReadInt64()); } }
    public sealed class MatrixReader : ContentTypeReader<Matrix> { protected internal override Matrix Read(ContentReader input, Matrix e) { return input.ReadMatrix(); } }
    public sealed class Vector2Reader : ContentTypeReader<Vector2> { protected internal override Vector2 Read(ContentReader input, Vector2 e) { return input.ReadVector2(); } }
    public sealed class Vector3Reader : ContentTypeReader<Vector3> { protected internal override Vector3 Read(ContentReader input, Vector3 e) { return input.ReadVector3(); } }
    public sealed class Vector4Reader : ContentTypeReader<Vector4> { protected internal override Vector4 Read(ContentReader input, Vector4 e) { return input.ReadVector4(); } }
    public sealed class QuaternionReader : ContentTypeReader<Quaternion> { protected internal override Quaternion Read(ContentReader input, Quaternion e) { return input.ReadQuaternion(); } }
    public sealed class ColorReader : ContentTypeReader<Color> { protected internal override Color Read(ContentReader input, Color e) { return input.ReadColor(); } }
    public sealed class BoundingSphereReader : ContentTypeReader<BoundingSphere> { protected internal override BoundingSphere Read(ContentReader input, BoundingSphere e) { return input.ReadBoundingSphere(); } }

    public sealed class PointReader : ContentTypeReader<Point>
    {
        protected internal override Point Read(ContentReader input, Point e) { int x = input.ReadInt32(); return new Point(x, input.ReadInt32()); }
    }

    public sealed class RectangleReader : ContentTypeReader<Rectangle>
    {
        protected internal override Rectangle Read(ContentReader input, Rectangle e)
        {
            int x = input.ReadInt32(), y = input.ReadInt32(), w = input.ReadInt32();
            return new Rectangle(x, y, w, input.ReadInt32());
        }
    }

    public sealed class BoundingBoxReader : ContentTypeReader<BoundingBox>
    {
        protected internal override BoundingBox Read(ContentReader input, BoundingBox e) { var min = input.ReadVector3(); return new BoundingBox(min, input.ReadVector3()); }
    }

    // Generic readers: mgrtlink's factory says whether the element types are value types (then
    // the elements have no type id).
    public sealed class ListReader<T> : ContentTypeReader<List<T>>
    {
        private readonly bool _valueType;
        public ListReader(bool elementIsValueType) { _valueType = elementIsValueType; }
        public override bool CanDeserializeIntoExistingObject { get { return true; } }

        protected internal override List<T> Read(ContentReader input, List<T> existing)
        {
            int count = input.ReadInt32();
            var list = existing ?? new List<T>(count);
            for (int i = 0; i < count; i++)
                list.Add(_valueType ? input.ReadRawObject<T>() : input.ReadObject<T>());
            return list;
        }
    }

    public sealed class ArrayReader<T> : ContentTypeReader<T[]>
    {
        private readonly bool _valueType;
        public ArrayReader(bool elementIsValueType) { _valueType = elementIsValueType; }

        protected internal override T[] Read(ContentReader input, T[] existing)
        {
            int count = input.ReadInt32();
            var array = new T[count];
            for (int i = 0; i < count; i++)
                array[i] = _valueType ? input.ReadRawObject<T>() : input.ReadObject<T>();
            return array;
        }
    }

    public sealed class DictionaryReader<TKey, TValue> : ContentTypeReader<Dictionary<TKey, TValue>>
    {
        private readonly bool _keyValueType, _valueValueType;
        public DictionaryReader(bool keyIsValueType, bool valueIsValueType) { _keyValueType = keyIsValueType; _valueValueType = valueIsValueType; }
        public override bool CanDeserializeIntoExistingObject { get { return true; } }

        protected internal override Dictionary<TKey, TValue> Read(ContentReader input, Dictionary<TKey, TValue> existing)
        {
            int count = input.ReadInt32();
            var dictionary = existing ?? new Dictionary<TKey, TValue>(count);
            for (int i = 0; i < count; i++)
            {
                TKey key = _keyValueType ? input.ReadRawObject<TKey>() : input.ReadObject<TKey>();
                TValue value = _valueValueType ? input.ReadRawObject<TValue>() : input.ReadObject<TValue>();
                dictionary.Add(key, value);
            }
            return dictionary;
        }
    }

    public sealed class NullableReader<T> : ContentTypeReader<T?> where T : struct
    {
        protected internal override T? Read(ContentReader input, T? existing)
        {
            if (!input.ReadBoolean()) return null;
            return input.ReadRawObject<T>();
        }
    }

    // Enums are written as their underlying value; mgrtlink makes one per enum (Int32 enums).
    public sealed class EnumReader<T> : ContentTypeReader<T>
    {
        private readonly Func<int, T> _convert;
        public EnumReader(Func<int, T> convert) { _convert = convert; }
        protected internal override T Read(ContentReader input, T existing) { return _convert(input.ReadInt32()); }
    }
}

namespace Microsoft.Xna.Framework.Content
{
    // Read by mgrtlink when it makes the readers of reflectively serialized types
    // (tools/translator/mgrtlink/ContentReaders.cs), then removed: no effect at run time.
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false)]
    public sealed class ContentSerializerAttribute : Attribute
    {
        public bool AllowNull { get; set; }
        public string CollectionItemName { get; set; }
        public string ElementName { get; set; }
        public bool FlattenContent { get; set; }
        public bool Optional { get; set; }
        public bool SharedResource { get; set; }
        public ContentSerializerAttribute() { AllowNull = true; }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false)]
    public sealed class ContentSerializerIgnoreAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
    public sealed class ContentSerializerRuntimeTypeAttribute : Attribute
    {
        public ContentSerializerRuntimeTypeAttribute(string runtimeType) { RuntimeType = runtimeType; }
        public string RuntimeType { get; private set; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
    public sealed class ContentSerializerTypeVersionAttribute : Attribute
    {
        public ContentSerializerTypeVersionAttribute(int typeVersion) { TypeVersion = typeVersion; }
        public int TypeVersion { get; private set; }
    }
}
