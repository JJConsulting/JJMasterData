using System.Collections.Generic;

namespace JJMasterData.Core.DataManager.Importation.Background;

public sealed class ImportJobResult
{
    public required long TotalProcessed { get; set; }
    public required int Inserted { get; set; }
    public required int Updated { get; set; }
    public required int Deleted { get; set; }
    public required int Ignored { get; set; }
    public required int Errors { get; set; }
    public required List<string> ErrorMessages { get; set; }
}