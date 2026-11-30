namespace SharkSave {
    // Game-specific checks that run after the structural rules, before a save is written or a load is accepted.
    public interface ISaveValidator {
        Result Validate(SaveData data);
    }
}
