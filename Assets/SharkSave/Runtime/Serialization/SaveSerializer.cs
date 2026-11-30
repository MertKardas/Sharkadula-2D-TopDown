using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace SharkSave {
    public static class SaveSerializer {
        private static readonly JsonSerializerSettings Settings = new() {
            TypeNameHandling = TypeNameHandling.None,
            MaxDepth = 64,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            MissingMemberHandling = MissingMemberHandling.Ignore,
            ReferenceLoopHandling = ReferenceLoopHandling.Error,
            DateTimeZoneHandling = DateTimeZoneHandling.Utc,
            // Keeps date-like strings inside component tokens as strings; typed DateTime members still parse.
            DateParseHandling = DateParseHandling.None,
            ContractResolver = new DefaultContractResolver {
                NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false }
            },
            Converters = { new UnityJsonConverter() }
        };

        public static JsonSerializer Serializer { get; } = JsonSerializer.Create(Settings);

        public static string Serialize(SaveFile file, bool pretty) =>
            JsonConvert.SerializeObject(file, pretty ? Formatting.Indented : Formatting.None, Settings);

        public static Result<SaveFile> Deserialize(string json) {
            SaveFile file;
            try {
                file = JsonConvert.DeserializeObject<SaveFile>(json ?? string.Empty, Settings);
            } catch (Exception e) {
                // Converters surface wrong value types as FormatException/InvalidCastException, not JsonException.
                return Result<SaveFile>.Fail("Save file is not valid JSON: " + e.Message);
            }
            if (file == null) return Result<SaveFile>.Fail("Save file is empty.");
            if (file.FormatVersion != SaveFile.CurrentFormatVersion)
                return Result<SaveFile>.Fail($"Unsupported save format version {file.FormatVersion}; expected {SaveFile.CurrentFormatVersion}.");
            if (file.Metadata == null) return Result<SaveFile>.Fail("Save file has no metadata.");
            if (file.Data?.Objects == null) return Result<SaveFile>.Fail("Save file has no data.");
            foreach (var (id, record) in file.Data.Objects)
                if (record?.Components == null) return Result<SaveFile>.Fail($"Save record '{id}' is empty.");
            return Result<SaveFile>.Ok(file);
        }

        public static JToken ToToken(object state) =>
            state == null ? JValue.CreateNull() : JToken.FromObject(state, Serializer);

        public static object FromToken(JToken token, Type type) => token.ToObject(type, Serializer);
    }
}
