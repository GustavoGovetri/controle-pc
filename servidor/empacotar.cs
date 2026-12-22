// Monta o pacote do Linux: dotnet run empacotar.cs -- <publicado> <fontes> <saida.tar.gz>
// O tar do Windows não sabe marcar um arquivo como executável, e sem isso o instalar.sh não abriria no Linux.
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

var (publicado, fontes, saida) = (args[0], args[1], args[2]);
const UnixFileMode comum = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
const UnixFileMode executavel = comum | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

using var pacote = new TarWriter(new GZipStream(File.Create(saida), CompressionLevel.SmallestSize), TarEntryFormat.Pax);
var arquivos = Directory.GetFiles(publicado).Where(a => Path.GetExtension(a) is "" or ".so")
    .Concat(new[] { "instalar.sh", "LEIA-ME.txt", "icone.png" }.Select(n => Path.Combine(fontes, n)));
foreach (var arquivo in arquivos)
{
    var dados = File.ReadAllBytes(arquivo);
    if (Path.GetExtension(arquivo) is ".sh" or ".txt") // no Linux, um \r no fim da linha quebraria o script
        dados = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(dados).Replace("\r\n", "\n"));
    pacote.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "ControlePC-Linux/" + Path.GetFileName(arquivo))
    {
        DataStream = new MemoryStream(dados),
        Mode = Path.GetExtension(arquivo) is "" or ".sh" ? executavel : comum,
        ModificationTime = DateTimeOffset.Now,
    });
}
