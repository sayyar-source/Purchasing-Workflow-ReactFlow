using SatinAlma.Domain;

namespace SatinAlma.Endpoints;

/// <summary>Adresteki "request" / "offer" kısmı. Enum'lar adreste büyük-küçük harfe duyarlı bağlandığı için gerekli.</summary>
public readonly record struct DocType(DocumentType Value)
{
    public static bool TryParse(string? text, out DocType result)
    {
        var ok = Enum.TryParse<DocumentType>(text, ignoreCase: true, out var value) && Enum.IsDefined(value);
        result = new(value);
        return ok;
    }

    public static implicit operator DocumentType(DocType t) => t.Value;
}
