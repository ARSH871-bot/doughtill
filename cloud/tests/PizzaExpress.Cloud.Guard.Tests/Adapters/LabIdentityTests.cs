using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PizzaExpress.Cloud.Guard.Tests.Adapters;

[TestClass]
public class LabIdentityTests
{
    [TestMethod]
    public void HasLabIdentity_ProperLab_True_WhateverExpiresSays()
    {
        Assert.IsTrue(LabRules.HasLabIdentity(TestData.Lab("rg-pe-lab-demo", "2026-12-22T05:00:00Z")));
        Assert.IsTrue(LabRules.HasLabIdentity(TestData.Lab("rg-pe-lab-demo", "2099-01-01T00:00:00Z")), "far-future expires is still provably a lab (R-C8)");
        Assert.IsTrue(LabRules.HasLabIdentity(TestData.Lab("rg-pe-lab-demo", "garbage")));
        Assert.IsTrue(LabRules.HasLabIdentity(TestData.Rg("rg-pe-lab-demo", ("project", "pizza-express"), ("tier", "lab"))), "no expires tag at all");
    }

    [TestMethod]
    public void HasLabIdentity_LookAlikes_False()
    {
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Lab("rg-pe-lab", "2026-12-22T05:00:00Z")), "no dash");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Lab("RG-PE-LAB-demo", "2026-12-22T05:00:00Z")), "upper case name");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Lab("rg-pe-lab-Demo", "2026-12-22T05:00:00Z")), "upper case after the prefix");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Lab("rg-pe-lab-demo ", "2026-12-22T05:00:00Z")), "trailing space");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Lab("rg-pe-lab-", "2026-12-22T05:00:00Z")), "nothing after the prefix");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Lab("rg-pe-core", "2026-12-22T05:00:00Z")), "not the lab prefix");
    }

    [TestMethod]
    public void HasLabIdentity_WrongOrMissingTags_False()
    {
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Rg("rg-pe-lab-demo", ("tier", "lab"))), "project missing");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Rg("rg-pe-lab-demo", ("project", "pizza-express"))), "tier missing");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Rg("rg-pe-lab-demo", ("project", "other"), ("tier", "lab"))), "another project");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Rg("rg-pe-lab-demo", ("project", "Pizza-Express"), ("tier", "lab"))), "value case");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Rg("rg-pe-lab-demo", ("Project", "pizza-express"), ("tier", "lab"))), "key case");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Rg("rg-pe-lab-demo", ("project", "pizza-express"), ("Tier", "lab"))), "tier key case");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Rg("rg-pe-lab-demo", ("project", "pizza-express"), ("tier", "core"))), "core tier with the lab prefix");
        Assert.IsFalse(LabRules.HasLabIdentity(TestData.Rg("rg-pe-lab-demo", ("project", "pizza-express"), ("tier", "LAB"))), "tier value case");
    }

    [TestMethod]
    public void HasLabIdentity_NullGroup_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => LabRules.HasLabIdentity(null!));
}
