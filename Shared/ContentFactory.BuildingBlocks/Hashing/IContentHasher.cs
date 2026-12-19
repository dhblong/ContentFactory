namespace ContentFactory.BuildingBlocks.Hashing;

public interface IContentHasher
{
    string Hash(string content);
}
