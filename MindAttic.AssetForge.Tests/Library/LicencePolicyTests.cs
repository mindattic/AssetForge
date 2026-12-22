using MindAttic.AssetForge.Library;

namespace MindAttic.AssetForge.Tests.Library;

public class LicencePolicyTests
{
    private const string KenneyText = """
        Impact Sounds (1.0)
        Created/distributed by Kenney (www.kenney.nl)
        License: (Creative Commons Zero, CC0)
        http://creativecommons.org/publicdomain/zero/1.0/
        This content is free to use in personal, educational and commercial projects.
        Support us by crediting Kenney or www.kenney.nl (this is not mandatory)
        """;

    private const string CcByText = """
        Sword Sounds
        Author: Someone Else
        Licensed under Creative Commons Attribution 4.0 International
        https://creativecommons.org/licenses/by/4.0/
        The text of the Creative Commons public licenses is dedicated to the public domain under the CC0 Public Domain Dedication.
        """;

    private string _pack = "";

    [SetUp]
    public void SetUp()
    {
        _pack = Path.Combine(Path.GetTempPath(), "assetforge-licence-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_pack);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_pack, recursive: true);

    private void Write(string relPath, string text)
    {
        var path = Path.Combine(_pack, relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [TestCase("cc0-1.0", "cc0-1.0")]
    [TestCase("cc0", "cc0-1.0")]
    [TestCase("kenney-cc0", "cc0-1.0")]
    [TestCase("CC-BY-4.0", "cc-by-4.0")]
    [TestCase("CC BY 3.0", "cc-by-3.0")]
    [TestCase("CC-BY", "cc-by")]
    [TestCase("cc-by-nc-4.0", "cc-by-nc")]
    [TestCase("cc-by-nc-nd-4.0", "cc-by-nc-nd")]
    [TestCase("cc-by-sa-4.0", "cc-by-sa")]
    [TestCase("Attribution-NonCommercial-ShareAlike 4.0 International", "cc-by-nc-sa")]
    [TestCase("GPLv3", "gpl")]
    [TestCase("Free for personal use", "personal-use")]
    [TestCase("Free for personal and commercial use", "unknown")]
    [TestCase("CC0, for commercial and non-commercial projects", "cc0-1.0")]
    [TestCase("This is not CC0", "unknown")]
    [TestCase("Copyright 2020 Studio. All rights reserved.", "all-rights-reserved")]
    [TestCase("Copyright 2020 Foundry. All rights reserved. SIL Open Font License, Version 1.1", "ofl-1.1")]
    [TestCase("Sonniss.com GDC Game Audio Bundle: royalty free, commercially usable", "sonniss-gdc")]
    [TestCase("Models CC-BY 4.0, scripts MIT License", "unknown")]
    [TestCase("Also sold on the Unity Asset Store", "unknown")]
    [TestCase("", "unknown")]
    [TestCase(null, "unknown")]
    public void Classify_NamesTheLicence(string? text, string expected) =>
        Assert.That(LicencePolicy.Classify(text).Id, Is.EqualTo(expected));

    [Test]
    public void Verdicts_FollowTheOwnersGate()
    {
        Assert.Multiple(() =>
        {
            Assert.That(LicencePolicy.Known["cc0-1.0"].Verdict, Is.EqualTo(LicenceVerdict.Accept));
            Assert.That(LicencePolicy.Known["cc-by-4.0"].AttributionRequired, Is.True);
            Assert.That(LicencePolicy.Known["ofl-1.1"].Verdict, Is.EqualTo(LicenceVerdict.AcceptAttribution));
            Assert.That(LicencePolicy.Known["sonniss-gdc"].RedistributionOk, Is.False);
            Assert.That(LicencePolicy.Known["unity-asset-store-eula"].RedistributionOk, Is.False);
            foreach (var id in new[] { "cc-by-nc", "cc-by-nd", "cc-by-sa", "gpl", "personal-use", "all-rights-reserved", "unknown" })
                Assert.That(LicencePolicy.IsUsable(LicencePolicy.Known[id]), Is.False, id);
        });
    }

    [Test]
    public void Detect_ReadsKenneysLicence()
    {
        Write("License.txt", KenneyText);
        var detected = LicenceDetector.Detect(_pack);
        Assert.That(detected.Licence.Id, Is.EqualTo("cc0-1.0"));
        Assert.That(detected.EvidenceFile, Does.EndWith("License.txt"));
    }

    [Test]
    public void Detect_ReadsCcByWithItsAuthor()
    {
        Write("readme.md", CcByText);
        var detected = LicenceDetector.Detect(_pack);
        Assert.That(detected.Licence.Id, Is.EqualTo("cc-by-4.0"));
        Assert.That(detected.AttributionLine, Is.EqualTo("Someone Else"));
    }

    [Test]
    public void Detect_NoLicenceFileIsUnknown()
    {
        Write("sword.wav", "x");
        Assert.That(LicenceDetector.Detect(_pack).Licence.Id, Is.EqualTo("unknown"));
    }

    [Test]
    public void Detect_ARejectingTextWins()
    {
        Write("License.txt", KenneyText);
        Write("Readme.txt", "The bonus track is for personal use only.");
        Assert.That(LicenceDetector.Detect(_pack).Licence.Verdict, Is.EqualTo(LicenceVerdict.Reject));
    }

    [Test]
    public void Detect_StepsIntoAWrapperFolderButNotASubfolder()
    {
        Write("Pack/License.txt", KenneyText);
        Assert.That(LicenceDetector.Detect(_pack).Licence.Id, Is.EqualTo("cc0-1.0"));
        Write("sword.wav", "x");
        Assert.That(LicenceDetector.Detect(_pack).Licence.Id, Is.EqualTo("unknown"));
    }
}
