namespace PetAtlas.Models;

/// <summary>
/// A titled group of documents ("Today", "Yesterday", ...).
/// CollectionView with IsGrouped="True" needs each group to be a list itself,
/// which is why this class inherits List.
/// </summary>
public class DocumentGroup : List<RecentDocument>
{
    public DocumentGroup(string name, IEnumerable<RecentDocument> documents) : base(documents)
    {
        Name = name;
    }

    public string Name { get; }
}
