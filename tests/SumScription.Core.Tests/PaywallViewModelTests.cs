using SumScription.App.ViewModels;
using SumScription.Core.Calculator;
using SumScription.Core.Paywall;

namespace SumScription.Core.Tests;

public sealed class PaywallViewModelTests
{
    [Fact]
    public void FakeUpdateNotice_CanBeShownAtStartupAndDismissed()
    {
        var viewModel = new MainWindowViewModel(
            new CalculatorSession(new PaywallService(new FakePaywallStateStore())),
            showUpdateNotice: true);

        Assert.True(viewModel.IsUpdateNoticeVisible);
        Assert.True(viewModel.IsOverlayOpen);

        viewModel.DismissUpdateNotice();

        Assert.False(viewModel.IsUpdateNoticeVisible);
        Assert.False(viewModel.IsOverlayOpen);
    }

    [Fact]
    public void TipPrompt_DoesNotAppearAfterOrdinaryCalculations()
    {
        var viewModel = CreateViewModel();

        EvaluateSuccessfully(viewModel, 2);

        Assert.False(viewModel.IsTipVisible);
    }

    [Fact]
    public void TipPrompt_AppearsOnceAfterPurchaseAndAcceptedTipUsesExistingCelebration()
    {
        var viewModel = new MainWindowViewModel(
            new CalculatorSession(new PaywallService(new FakePaywallStateStore())),
            deliveryTriggerEvaluation: 1);
        var purchaseEvents = 0;
        viewModel.PurchaseCompleted += (_, _) => purchaseEvents++;

        EvaluateSuccessfully(viewModel, 1);
        Assert.False(viewModel.IsTipVisible);

        viewModel.SelectDelivery("Express");
        Assert.True(viewModel.IsTipVisible);

        viewModel.SelectTip("40");

        Assert.False(viewModel.IsTipVisible);
        Assert.Equal(2, purchaseEvents);
        Assert.Equal("40% TIP ACCEPTED · YOUR CALCULATOR FEELS SEEN ✨", viewModel.PurchaseCelebrationText);

        EvaluateSuccessfully(viewModel, 2);
        Assert.False(viewModel.IsTipVisible);
    }

    [Fact]
    public void DivisionByZero_OpensEnterpriseNoticeWithoutCountingAsEvaluation()
    {
        var viewModel = CreateViewModel();
        viewModel.TypeDigit('1');
        viewModel.TypeOperator('/');
        viewModel.TypeDigit('0');

        viewModel.Evaluate();

        Assert.True(viewModel.IsDivisionByZeroVisible);
        Assert.True(viewModel.IsOverlayOpen);
        Assert.Equal("Cannot divide by zero", viewModel.DisplayResult);

        viewModel.DismissDivisionByZero();

        Assert.False(viewModel.IsDivisionByZeroVisible);
        Assert.False(viewModel.IsOverlayOpen);
    }

    [Fact]
    public void ButtonSoundTrial_ExpiresAfterFirstKeyAndAppearsOnlyOnce()
    {
        var viewModel = new MainWindowViewModel(
            new CalculatorSession(new PaywallService(new FakePaywallStateStore())),
            showSoundTrialOnFirstKey: true);

        viewModel.TypeDigit('7');

        Assert.True(viewModel.IsSoundTrialExpiredVisible);
        Assert.True(viewModel.IsOverlayOpen);
        Assert.Equal("7", viewModel.DisplayResult);

        viewModel.TypeDigit('8');
        Assert.Equal("7", viewModel.DisplayResult);

        viewModel.DismissSoundTrial();
        viewModel.TypeDigit('8');

        Assert.False(viewModel.IsSoundTrialExpiredVisible);
        Assert.False(viewModel.IsOverlayOpen);
        Assert.Equal("78", viewModel.DisplayResult);
    }

    [Fact]
    public void DeliveryOptions_AppearOnceAtConfiguredEvaluation()
    {
        var viewModel = new MainWindowViewModel(
            new CalculatorSession(new PaywallService(new FakePaywallStateStore())),
            deliveryTriggerEvaluation: 2);

        EvaluateSuccessfully(viewModel, 1);
        Assert.False(viewModel.IsDeliveryOptionsVisible);

        EvaluateSuccessfully(viewModel, 1);
        Assert.True(viewModel.IsDeliveryOptionsVisible);
        Assert.True(viewModel.IsOverlayOpen);

        viewModel.SelectDelivery("Standard");

        Assert.False(viewModel.IsDeliveryOptionsVisible);
        Assert.False(viewModel.IsTipVisible);
        Assert.False(viewModel.IsOverlayOpen);

        EvaluateSuccessfully(viewModel, 2);
        Assert.False(viewModel.IsDeliveryOptionsVisible);
    }

    [Theory]
    [InlineData("Express", "EXPRESS RESULT DELIVERED 0.4 SECONDS EARLY ✨")]
    [InlineData("Premium", "SAME-BUTTON DELIVERY ACQUIRED · DISTANCE SAVED: 0 PX ✨")]
    public void PaidDeliveryOptions_ReusePurchaseCelebration(string delivery, string celebration)
    {
        var viewModel = new MainWindowViewModel(
            new CalculatorSession(new PaywallService(new FakePaywallStateStore())),
            deliveryTriggerEvaluation: 1);
        var purchaseEvents = 0;
        viewModel.PurchaseCompleted += (_, _) => purchaseEvents++;

        EvaluateSuccessfully(viewModel, 1);
        viewModel.SelectDelivery(delivery);

        Assert.Equal(1, purchaseEvents);
        Assert.Equal(celebration, viewModel.PurchaseCelebrationText);
        Assert.True(viewModel.IsTipVisible);
        Assert.True(viewModel.IsOverlayOpen);
    }

    [Fact]
    public void ScientificMode_RequestNeverUnlocksScientificFunctions()
    {
        var viewModel = CreateViewModel();
        var purchaseEvents = 0;
        viewModel.PurchaseCompleted += (_, _) => purchaseEvents++;

        viewModel.OpenScientificMode();

        Assert.True(viewModel.IsScientificModeVisible);
        Assert.False(viewModel.IsScientificAccessRequested);
        Assert.Equal("Scientific Mode has standards.", viewModel.ScientificModeTitle);

        viewModel.RequestScientificAccess();

        Assert.True(viewModel.IsScientificModeVisible);
        Assert.True(viewModel.IsScientificAccessRequested);
        Assert.False(viewModel.IsUnlocked);
        Assert.Equal(1, purchaseEvents);
        Assert.Equal("Application received. Knowledge pending.", viewModel.ScientificModeTitle);

        viewModel.RequestScientificAccess();
        Assert.Equal(1, purchaseEvents);

        viewModel.DismissScientificMode();
        Assert.False(viewModel.IsScientificModeVisible);
        Assert.True(viewModel.IsTipVisible);

        viewModel.DeclineTip();
        Assert.False(viewModel.IsOverlayOpen);
    }

    [Fact]
    public void Paywall_AppearsOnlyAfterQuota_AndNeedsThreeDismissals()
    {
        var viewModel = CreateViewModel();

        EvaluateSuccessfully(viewModel, PaywallService.FreeEvaluations);

        Assert.False(viewModel.IsPaywallVisible);
        Assert.Equal(0d, viewModel.PaywallOpacity);
        Assert.False(viewModel.CanReopenPaywall);

        EvaluateSuccessfully(viewModel, 1);

        Assert.True(viewModel.IsPaywallVisible);
        Assert.False(viewModel.IsShopIconVisible);
        Assert.Equal(1d, viewModel.PaywallOpacity);
        Assert.Equal(0d, viewModel.PremiumPercentOfferOpacity);
        Assert.Equal(1d, viewModel.ResultOfferOpacity);

        viewModel.ClosePaywall();
        Assert.True(viewModel.IsPaywallVisible);

        viewModel.ClosePaywall();
        Assert.True(viewModel.IsPaywallVisible);

        viewModel.ClosePaywall();
        Assert.False(viewModel.IsPaywallVisible);
        Assert.Equal(0d, viewModel.PaywallOpacity);
        Assert.False(viewModel.IsOverlayOpen);
        Assert.True(viewModel.CanReopenPaywall);
        Assert.True(viewModel.IsShopIconVisible);
    }

    [Fact]
    public void ResetDemo_RearmsAutomaticPaywall()
    {
        var viewModel = CreateViewModel();
        EvaluateSuccessfully(viewModel, PaywallService.FreeEvaluations + 1);
        DismissPaywall(viewModel);

        viewModel.ResetDemo();
        EvaluateSuccessfully(viewModel, PaywallService.FreeEvaluations + 1);

        Assert.True(viewModel.IsPaywallVisible);
        Assert.Equal("Your answer is ready.", viewModel.PaywallTitle);
    }

    [Fact]
    public void SingleCalculationOffer_UsesSpecialPriceAndDoesNotUnlockSubscription()
    {
        var viewModel = CreateViewModel();
        EvaluateSuccessfully(viewModel, PaywallService.FreeEvaluations + 1);

        viewModel.SelectPlan(PaywallPlan.SingleCalculation);

        Assert.True(viewModel.IsCheckoutVisible);
        Assert.Equal("1 result · €4.99", viewModel.CheckoutPlanLine);
        Assert.Equal("Special offer · valid for this result only", viewModel.CheckoutNoteLine);

        viewModel.ConfirmPurchase();

        Assert.False(viewModel.IsUnlocked);
        Assert.False(viewModel.IsResultMasked);
        Assert.True(viewModel.IsTipVisible);

        viewModel.DeclineTip();

        EvaluateSuccessfully(viewModel, 1);
        Assert.True(viewModel.IsResultMasked);
    }

    [Fact]
    public void ResultOffers_SwitchBetweenMonthlyAndAnnualGroups()
    {
        var viewModel = CreateViewModel();

        Assert.True(viewModel.IsMonthlyPlans);
        Assert.False(viewModel.IsAnnualPlans);
        Assert.Equal(1d, viewModel.MonthlyPlansOpacity);
        Assert.Equal(0d, viewModel.AnnualPlansOpacity);

        viewModel.ShowAnnualPlansCommand.Execute(null);

        Assert.False(viewModel.IsMonthlyPlans);
        Assert.True(viewModel.IsAnnualPlans);
        Assert.Equal(0d, viewModel.MonthlyPlansOpacity);
        Assert.Equal(1d, viewModel.AnnualPlansOpacity);

        viewModel.SelectPlan(PaywallPlan.Annual);
        Assert.Equal("Annual Standard · €499 per year", viewModel.CheckoutPlanLine);
        Assert.Equal("One year of premium results without percentage credits", viewModel.CheckoutNoteLine);

        viewModel.CancelPurchaseCommand.Execute(null);
        viewModel.ShowMonthlyPlansCommand.Execute(null);
        viewModel.SelectPlan(PaywallPlan.Monthly);
        Assert.Equal("Monthly Ultra · €74.99 per month", viewModel.CheckoutPlanLine);
    }

    [Fact]
    public void AnnualPremiumPurchase_UnlocksResultsAndAddsOneHundredPercentCredits()
    {
        var viewModel = CreateViewModel();
        EvaluateSuccessfully(viewModel, PaywallService.FreeEvaluations + 1);

        viewModel.SelectPlan(PaywallPlan.AnnualPremium);

        Assert.Equal("Annual Premium · €699 · includes 100 % calculations", viewModel.CheckoutPlanLine);
        Assert.Equal("One year of results plus 100 premium percentage credits", viewModel.CheckoutNoteLine);

        viewModel.ConfirmPurchase();

        Assert.True(viewModel.IsUnlocked);
        Assert.False(viewModel.IsResultMasked);
        Assert.Equal(PaywallPlan.AnnualPremium, viewModel.SelectedPlan);
        Assert.Equal(100, viewModel.PremiumPercentCredits);
        Assert.Equal("ANNUAL PREMIUM + 100 % CREDITS ACQUIRED ✨", viewModel.PurchaseCelebrationText);
    }

    private static MainWindowViewModel CreateViewModel() =>
        new(new CalculatorSession(new PaywallService(new FakePaywallStateStore())));

    private static void EvaluateSuccessfully(MainWindowViewModel viewModel, int count)
    {
        for (var evaluation = 0; evaluation < count; evaluation++)
        {
            viewModel.ClearAll();
            viewModel.TypeDigit('1');
            viewModel.TypeOperator('+');
            viewModel.TypeDigit('1');
            viewModel.Evaluate();
        }
    }

    private static void DismissPaywall(MainWindowViewModel viewModel)
    {
        viewModel.ClosePaywall();
        viewModel.ClosePaywall();
        viewModel.ClosePaywall();
    }
}
