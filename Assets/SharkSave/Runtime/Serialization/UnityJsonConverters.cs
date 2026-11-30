using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace SharkSave {
    // Unity structs expose computed properties (normalized, eulerAngles…) that loop or bloat under the default contract.
    internal sealed class UnityJsonConverter : JsonConverter {
        public override bool CanConvert(Type type) => IsUnityStruct(Nullable.GetUnderlyingType(type) ?? type);

        private static bool IsUnityStruct(Type type) =>
            type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4) || type == typeof(Vector2Int)
            || type == typeof(Vector3Int) || type == typeof(Quaternion) || type == typeof(Color);

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) {
            writer.WriteStartObject();
            switch (value) {
                case Vector2 v: Write(writer, ("x", v.x), ("y", v.y)); break;
                case Vector3 v: Write(writer, ("x", v.x), ("y", v.y), ("z", v.z)); break;
                case Vector4 v: Write(writer, ("x", v.x), ("y", v.y), ("z", v.z), ("w", v.w)); break;
                case Quaternion q: Write(writer, ("x", q.x), ("y", q.y), ("z", q.z), ("w", q.w)); break;
                case Color c: Write(writer, ("r", c.r), ("g", c.g), ("b", c.b), ("a", c.a)); break;
                case Vector2Int v: WriteInts(writer, ("x", v.x), ("y", v.y)); break;
                case Vector3Int v: WriteInts(writer, ("x", v.x), ("y", v.y), ("z", v.z)); break;
            }
            writer.WriteEndObject();
        }

        public override object ReadJson(JsonReader reader, Type type, object existing, JsonSerializer serializer) {
            if (reader.TokenType == JsonToken.Null) {
                if (Nullable.GetUnderlyingType(type) != null) return null;
                throw new JsonSerializationException($"Null is not a valid {type.Name}.");
            }
            var o = JObject.Load(reader);
            float F(string name) => o.Value<float?>(name) ?? 0f;
            int I(string name) => o.Value<int?>(name) ?? 0;
            var target = Nullable.GetUnderlyingType(type) ?? type;
            if (target == typeof(Vector2)) return new Vector2(F("x"), F("y"));
            if (target == typeof(Vector3)) return new Vector3(F("x"), F("y"), F("z"));
            if (target == typeof(Vector4)) return new Vector4(F("x"), F("y"), F("z"), F("w"));
            if (target == typeof(Quaternion)) return new Quaternion(F("x"), F("y"), F("z"), F("w"));
            if (target == typeof(Color)) return new Color(F("r"), F("g"), F("b"), F("a"));
            if (target == typeof(Vector2Int)) return new Vector2Int(I("x"), I("y"));
            return new Vector3Int(I("x"), I("y"), I("z"));
        }

        private static void Write(JsonWriter writer, params (string name, float value)[] fields) {
            foreach (var (name, value) in fields) {
                writer.WritePropertyName(name);
                writer.WriteValue(value);
            }
        }

        private static void WriteInts(JsonWriter writer, params (string name, int value)[] fields) {
            foreach (var (name, value) in fields) {
                writer.WritePropertyName(name);
                writer.WriteValue(value);
            }
        }
    }
}
