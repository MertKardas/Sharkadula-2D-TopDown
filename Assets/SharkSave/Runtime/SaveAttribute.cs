using System;

namespace SharkSave {
    // Saves this field or property with its SaveableEntity. The key defaults to the member name;
    // set it to keep reading old saves after renaming the member.
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class SaveAttribute : Attribute {
        public SaveAttribute(string key = null) { Key = key; }
        public string Key { get; }
    }
}
