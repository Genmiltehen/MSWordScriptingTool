using Md2Docx.Config;

namespace Md2Docx.Preprocessor;

/// <summary>Состояние препроцессора: счётчики и каталог входного файла.</summary>
public sealed class PreprocessorContext
{
    public string SourceDirectory { get; }
    public MappingConfig Config { get; }

    public int Chapter { get; private set; }
    public int Section { get; private set; }
    public int Subsection { get; private set; }
    public int ImageCounter { get; private set; }

    public PreprocessorContext(string sourceDirectory, MappingConfig config)
    {
        SourceDirectory = sourceDirectory;
        Config = config;
    }

    public void NextChapter()
    {
        Chapter++;
        Section = 0;
        Subsection = 0;
        ImageCounter = 0;
    }

    public void NextSection()
    {
        Section++;
        Subsection = 0;
    }

    public void NextSubsection() => Subsection++;

    public void NextImage() => ImageCounter++;
}
