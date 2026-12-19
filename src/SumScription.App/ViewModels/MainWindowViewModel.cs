using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using SumScription.Core.Calculator;
using SumScription.Core.Paywall;

namespace SumScription.App.ViewModels;

/// <summary>Coordinates calculator display, overlays, commands, and parody purchases.</summary>
public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private const int FadedHistoryRows = 5;

    private readonly CalculatorSession _session;
    private readonly ObservableCollection<HistoryRow> _history = [];

    private bool _paywallShownThisRun;
    private bool _isPaywallVisible;
    private bool _isCheckoutVisible;
    private bool _isTipVisible;
    private bool _isUpdateNoticeVisible;
    private bool _isDivisionByZeroVisible;
    private bool _isDeliveryOptionsVisible;
    private bool _isSoundTrialExpiredVisible;
    private bool _isScientificModeVisible;
    private bool _tipShownThisRun;
    private bool _tipPendingAfterPurchase;
    private bool _deliveryOptionsShownThisRun;
    private bool _soundTrialShownThisRun;
    private bool _scientificAccessRequested;
    private int _visibleEvaluationsThisRun;
    private readonly int _deliveryTriggerEvaluation;
    private readonly bool _showSoundTrialOnFirstKey;
    private int _paywallDismissalStep;
    private PaywallReason _paywallReason;
    private bool _pendingPercent;
    private bool _showAnnualPlans;
    private PaywallPlan _selectedPlan = PaywallPlan.Monthly;
    private PremiumPercentPack _selectedPremiumPercentPack = PremiumPercentPack.Ten;
    private string _expressionText = string.Empty;
    private string _displayResult = "0";
    private string _purchaseCelebrationText = "PREMIUM ARITHMETIC ACQUIRED ✨";
    private bool _hasError;
    private bool _isResultMasked;

    /// <summary>Creates the view model for a calculator session.</summary>
    public MainWindowViewModel(
        CalculatorSession session,
        bool showUpdateNotice = false,
        int? deliveryTriggerEvaluation = null,
        bool showSoundTrialOnFirstKey = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _deliveryTriggerEvaluation = deliveryTriggerEvaluation ?? int.MaxValue;
        if (deliveryTriggerEvaluation.HasValue && _deliveryTriggerEvaluation is < 1 or > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(deliveryTriggerEvaluation));
        }

        _showSoundTrialOnFirstKey = showSoundTrialOnFirstKey;

        _isUpdateNoticeVisible = showUpdateNotice;

        DigitCommand = new RelayCommand(parameter => RunDigit(AsText(parameter)));
        SeparatorCommand = new RelayCommand(_ => TypeSeparator());
        OperatorCommand = new RelayCommand(parameter => RunOperator(AsText(parameter)));
        EqualsCommand = new RelayCommand(_ => Evaluate());
        ToggleSignCommand = new RelayCommand(_ => ToggleSign());
        PercentCommand = new RelayCommand(_ => Percent());
        BackspaceCommand = new RelayCommand(_ => Backspace());
        ClearEntryCommand = new RelayCommand(_ => ClearEntry());
        ClearAllCommand = new RelayCommand(_ => ClearAll());
        OpenPaywallCommand = new RelayCommand(_ => OpenPaywall());
        SelectPlanCommand = new RelayCommand(parameter => SelectPlan(AsText(parameter)));
        ShowMonthlyPlansCommand = new RelayCommand(_ => ShowAnnualPlans(false));
        ShowAnnualPlansCommand = new RelayCommand(_ => ShowAnnualPlans(true));
        SelectPremiumPercentPackCommand = new RelayCommand(parameter => SelectPremiumPercentPack(AsText(parameter)));
        ConfirmPurchaseCommand = new RelayCommand(_ => ConfirmPurchase());
        CancelPurchaseCommand = new RelayCommand(_ => CancelCheckout());
        DismissUpdateNoticeCommand = new RelayCommand(_ => DismissUpdateNotice());
        SelectTipCommand = new RelayCommand(parameter => SelectTip(AsText(parameter)));
        DeclineTipCommand = new RelayCommand(_ => DeclineTip());
        DismissDivisionByZeroCommand = new RelayCommand(_ => DismissDivisionByZero());
        SelectDeliveryCommand = new RelayCommand(parameter => SelectDelivery(AsText(parameter)));
        DismissSoundTrialCommand = new RelayCommand(_ => DismissSoundTrial());
        OpenScientificModeCommand = new RelayCommand(_ => OpenScientificMode());
        RequestScientificAccessCommand = new RelayCommand(_ => RequestScientificAccess());
        DismissScientificModeCommand = new RelayCommand(_ => DismissScientificMode());

        Refresh();
    }

    /// <summary>A result appeared.</summary>
    public event EventHandler? Evaluated;

    /// <summary>An error appeared.</summary>
    public event EventHandler? ErrorAppeared;

    /// <summary>The parody paywall opened.</summary>
    public event EventHandler? PaywallOpened;

    /// <summary>The parody paywall advanced to its next refusal stage.</summary>
    public event EventHandler? PaywallDismissalAdvanced;

    /// <summary>The fictional checkout opened.</summary>
    public event EventHandler? CheckoutOpened;

    /// <summary>All overlays closed.</summary>
    public event EventHandler? OverlaysClosed;

    /// <summary>The fictional checkout closed.</summary>
    public event EventHandler? CheckoutClosed;

    /// <summary>A fictional purchase completed and should be celebrated.</summary>
    public event EventHandler? PurchaseCompleted;

    /// <summary>A small parody overlay opened.</summary>
    public event EventHandler? NoveltyOverlayOpened;

    /// <summary>The fictional scientific-access request advanced to its pending stage.</summary>
    public event EventHandler? ScientificAccessRequested;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Digit command whose parameter is the digit.</summary>
    public RelayCommand DigitCommand { get; }

    /// <summary>Decimal-separator command.</summary>
    public RelayCommand SeparatorCommand { get; }

    /// <summary>Operator command for +, -, *, /, or display symbols.</summary>
    public RelayCommand OperatorCommand { get; }

    /// <summary>Equals command.</summary>
    public RelayCommand EqualsCommand { get; }

    /// <summary>Sign-toggle command.</summary>
    public RelayCommand ToggleSignCommand { get; }

    /// <summary>Premium percentage operation.</summary>
    public RelayCommand PercentCommand { get; }

    /// <summary>Backspace command.</summary>
    public RelayCommand BackspaceCommand { get; }

    /// <summary>Clear-entry command.</summary>
    public RelayCommand ClearEntryCommand { get; }

    /// <summary>Clear-all command.</summary>
    public RelayCommand ClearAllCommand { get; }

    /// <summary>Opens the result paywall.</summary>
    public RelayCommand OpenPaywallCommand { get; }

    /// <summary>Selects a result-unlock plan from its enum name.</summary>
    public RelayCommand SelectPlanCommand { get; }

    /// <summary>Shows the monthly result offers.</summary>
    public RelayCommand ShowMonthlyPlansCommand { get; }

    /// <summary>Shows the annual result offers.</summary>
    public RelayCommand ShowAnnualPlansCommand { get; }

    /// <summary>Selects a premium percentage pack from its enum name.</summary>
    public RelayCommand SelectPremiumPercentPackCommand { get; }

    /// <summary>Confirms a fictional purchase.</summary>
    public RelayCommand ConfirmPurchaseCommand { get; }

    /// <summary>Cancels fictional checkout.</summary>
    public RelayCommand CancelPurchaseCommand { get; }

    /// <summary>Dismisses the occasional fake update notice.</summary>
    public RelayCommand DismissUpdateNoticeCommand { get; }

    /// <summary>Selects a fictional calculator tip.</summary>
    public RelayCommand SelectTipCommand { get; }

    /// <summary>Declines the fictional calculator tip.</summary>
    public RelayCommand DeclineTipCommand { get; }

    /// <summary>Closes the division-by-zero enterprise notice.</summary>
    public RelayCommand DismissDivisionByZeroCommand { get; }

    /// <summary>Selects a fictional result-delivery speed.</summary>
    public RelayCommand SelectDeliveryCommand { get; }

    /// <summary>Accepts the end of the free button-sound trial.</summary>
    public RelayCommand DismissSoundTrialCommand { get; }

    /// <summary>Opens the deliberately unattainable scientific-mode teaser.</summary>
    public RelayCommand OpenScientificModeCommand { get; }

    /// <summary>Submits a fictional Enterprise Supreme access request.</summary>
    public RelayCommand RequestScientificAccessCommand { get; }

    /// <summary>Closes the scientific-mode teaser.</summary>
    public RelayCommand DismissScientificModeCommand { get; }

    /// <summary>The visible expression.</summary>
    public string ExpressionText
    {
        get => _expressionText;
        private set => SetField(ref _expressionText, value);
    }

    /// <summary>The visible entry or result.</summary>
    public string DisplayResult
    {
        get => _displayResult;
        private set => SetField(ref _displayResult, value);
    }

    /// <summary>Whether an error is visible.</summary>
    public bool HasError
    {
        get => _hasError;
        private set => SetField(ref _hasError, value);
    }

    /// <summary>Whether the result is masked.</summary>
    public bool IsResultMasked
    {
        get => _isResultMasked;
        private set => SetField(ref _isResultMasked, value);
    }

    /// <summary>The selected result-unlock plan.</summary>
    public PaywallPlan SelectedPlan => _selectedPlan;

    /// <summary>Whether the monthly result offers are active.</summary>
    public bool IsMonthlyPlans => !_showAnnualPlans;

    /// <summary>Whether the annual result offers are active.</summary>
    public bool IsAnnualPlans => _showAnnualPlans;

    /// <summary>Opacity for the preloaded monthly offer group.</summary>
    public double MonthlyPlansOpacity => IsMonthlyPlans ? 1d : 0d;

    /// <summary>Opacity for the preloaded annual offer group.</summary>
    public double AnnualPlansOpacity => IsAnnualPlans ? 1d : 0d;

    /// <summary>The selected premium percentage pack.</summary>
    public PremiumPercentPack SelectedPremiumPercentPack => _selectedPremiumPercentPack;

    /// <summary>Whether the result paywall is fictionally unlocked.</summary>
    public bool IsUnlocked => _session.Paywall.State.IsUnlocked;

    /// <summary>Unused premium percentage calculations.</summary>
    public int PremiumPercentCredits => _session.Paywall.State.PremiumPercentCredits;

    /// <summary>Confirmation shown after a fictional purchase.</summary>
    public string PurchaseCelebrationText
    {
        get => _purchaseCelebrationText;
        private set => SetField(ref _purchaseCelebrationText, value);
    }

    /// <summary>Whether the result paywall can be reopened after its first appearance.</summary>
    public bool CanReopenPaywall => _paywallShownThisRun && !IsUnlocked;

    /// <summary>Whether the edge shop icon can be shown without competing with an overlay.</summary>
    public bool IsShopIconVisible => CanReopenPaywall && !IsOverlayOpen;

    /// <summary>Accessible result name that never leaks a masked value.</summary>
    public string ResultAutomationName => IsResultMasked ? "Result hidden" : "Result";

    /// <summary>Whether the current overlay sells percentage credits.</summary>
    public bool IsPremiumPercentPaywall => _paywallReason == PaywallReason.PremiumPercent;

    /// <summary>Whether the current overlay sells the result unlock.</summary>
    public bool IsResultPaywall => !IsPremiumPercentPaywall;

    /// <summary>Opacity for the preloaded premium percentage offers.</summary>
    public double PremiumPercentOfferOpacity => IsPremiumPercentPaywall ? 1d : 0d;

    /// <summary>Opacity for the preloaded result offers.</summary>
    public double ResultOfferOpacity => IsResultPaywall ? 1d : 0d;

    /// <summary>Whether the paywall is visible.</summary>
    public bool IsPaywallVisible
    {
        get => _isPaywallVisible;
        private set
        {
            if (SetField(ref _isPaywallVisible, value))
            {
                RaisePropertyChanged(nameof(PaywallOpacity));
                RaisePropertyChanged(nameof(IsOverlayOpen));
                RaisePropertyChanged(nameof(IsShopIconVisible));
            }
        }
    }

    /// <summary>Opacity used to keep the paywall preloaded without accepting input.</summary>
    public double PaywallOpacity => IsPaywallVisible ? 1d : 0d;

    /// <summary>Whether fictional checkout is visible.</summary>
    public bool IsCheckoutVisible
    {
        get => _isCheckoutVisible;
        private set
        {
            if (SetField(ref _isCheckoutVisible, value))
            {
                RaisePropertyChanged(nameof(IsOverlayOpen));
                RaisePropertyChanged(nameof(IsShopIconVisible));
            }
        }
    }

    /// <summary>Whether the fictional tipping prompt is visible.</summary>
    public bool IsTipVisible
    {
        get => _isTipVisible;
        private set => SetOverlayField(ref _isTipVisible, value);
    }

    /// <summary>Whether the occasional fake update notice is visible.</summary>
    public bool IsUpdateNoticeVisible
    {
        get => _isUpdateNoticeVisible;
        private set => SetOverlayField(ref _isUpdateNoticeVisible, value);
    }

    /// <summary>Whether division by zero requires an enterprise consultation.</summary>
    public bool IsDivisionByZeroVisible
    {
        get => _isDivisionByZeroVisible;
        private set => SetOverlayField(ref _isDivisionByZeroVisible, value);
    }

    /// <summary>Whether the result-delivery chooser is blocking the delivered result.</summary>
    public bool IsDeliveryOptionsVisible
    {
        get => _isDeliveryOptionsVisible;
        private set => SetOverlayField(ref _isDeliveryOptionsVisible, value);
    }

    /// <summary>Whether the expired button-sound trial notice is visible.</summary>
    public bool IsSoundTrialExpiredVisible
    {
        get => _isSoundTrialExpiredVisible;
        private set => SetOverlayField(ref _isSoundTrialExpiredVisible, value);
    }

    /// <summary>Whether the scientific-mode teaser is visible.</summary>
    public bool IsScientificModeVisible
    {
        get => _isScientificModeVisible;
        private set => SetOverlayField(ref _isScientificModeVisible, value);
    }

    /// <summary>Whether the fictional scientific-access request is pending forever.</summary>
    public bool IsScientificAccessRequested => _scientificAccessRequested;

    /// <summary>Headline for the current scientific-mode stage.</summary>
    public string ScientificModeTitle => IsScientificAccessRequested
        ? "Application received. Knowledge pending."
        : "Scientific Mode has standards.";

    /// <summary>Supporting copy for the current scientific-mode stage.</summary>
    public string ScientificModeMessage => IsScientificAccessRequested
        ? "Estimated review time: 6–8 fiscal years. Your monthly application fee begins immediately."
        : "sin, cos, √ and ln are reserved for Enterprise Supreme organisations with a documented relationship to advanced numbers.";

    /// <summary>Whether an overlay currently captures keyboard input.</summary>
    public bool IsOverlayOpen =>
        IsPaywallVisible ||
        IsCheckoutVisible ||
        IsTipVisible ||
        IsUpdateNoticeVisible ||
        IsDivisionByZeroVisible ||
        IsDeliveryOptionsVisible ||
        IsSoundTrialExpiredVisible ||
        IsScientificModeVisible;

    /// <summary>Banner copy for the current parody offer.</summary>
    public string PaywallBanner => IsPremiumPercentPaywall
        ? "⚡ BREAKING: THE % SIGN HAS A PRICE ⚡"
        : "⚡ TODAY ONLY: THE WORLD'S MOST EXPENSIVE ANSWER ⚡";

    /// <summary>Headline for the current refusal stage.</summary>
    public string PaywallTitle => (IsPremiumPercentPaywall, _paywallDismissalStep) switch
    {
        (true, 1) => "Wait. You would divide by 100 for free?",
        (true, 2) => "Final offer. Probably.*",
        (true, _) => "Percent is a premium feature.",
        (false, 1) => "Wait. Are you financially sure?",
        (false, 2) => "We will ask one final time.*",
        _ => "Your answer is ready.",
    };

    /// <summary>Supporting copy for the current refusal stage.</summary>
    public string PaywallMessage => (IsPremiumPercentPaywall, _paywallDismissalStep) switch
    {
        (true, 1) => "That tiny symbol represents decades of imaginary research and development.",
        (true, 2) => "*That was a lie. You may return to ordinary arithmetic after this.",
        (true, _) => "Advanced mathematics deserves an advanced invoice.",
        (false, 1) => "Without Pro, this result remains emotionally unavailable.",
        (false, 2) => "*That was a lie. You may actually continue after this.",
        _ => "Unfortunately, the answer now belongs to our Premium Results Department.",
    };

    /// <summary>Alternating text for the refusal button.</summary>
    public string PaywallCloseText => (IsPremiumPercentPaywall, _paywallDismissalStep) switch
    {
        (true, 1) => "I reject premium division",
        (true, 2) => "Keep my percentage locked",
        (true, _) => "No, I can divide manually",
        (false, 1) => "Yes, reject this incredible value",
        (false, 2) => "Ignore the final final offer",
        _ => "No thanks, I dislike answers",
    };

    /// <summary>History rows, newest first.</summary>
    public ObservableCollection<HistoryRow> History => _history;

    /// <summary>Whether history is empty.</summary>
    public bool IsHistoryEmpty => _history.Count == 0;

    /// <summary>Selected fictional checkout offer.</summary>
    public string CheckoutPlanLine => IsPremiumPercentPaywall
        ? _selectedPremiumPercentPack switch
        {
            PremiumPercentPack.One => "1 percentage calculation · €9.99",
            PremiumPercentPack.Ten => "10 percentage calculations · €69.99",
            PremiumPercentPack.Hundred => "100 percentage calculations · €599.00",
            _ => throw new ArgumentOutOfRangeException(),
        }
        : _selectedPlan switch
        {
            PaywallPlan.SingleCalculation => "1 result · €4.99",
            PaywallPlan.AnnualPremium => "Annual Premium · €699 · includes 100 % calculations",
            PaywallPlan.Annual => "Annual Standard · €499 per year",
            _ => "Monthly Ultra · €74.99 per month",
        };

    /// <summary>Secondary fictional checkout summary.</summary>
    public string CheckoutNoteLine => IsPremiumPercentPaywall
        ? _selectedPremiumPercentPack switch
        {
            PremiumPercentPack.One => "One premium calculation. No rollover. Maximum prestige.",
            PremiumPercentPack.Ten => "Save an imaginary 30%. Our accountants are devastated.",
            PremiumPercentPack.Hundred => "For percentage power users with premium expense accounts.",
            _ => throw new ArgumentOutOfRangeException(),
        }
        : _selectedPlan switch
        {
            PaywallPlan.SingleCalculation => "Special offer · valid for this result only",
            PaywallPlan.AnnualPremium => "One year of results plus 100 premium percentage credits",
            PaywallPlan.Annual => "One year of premium results without percentage credits",
            _ => "Renews monthly · cancellable at any time",
        };

    /// <summary>Handles a digit from keyboard input.</summary>
    public void TypeDigit(char digit)
    {
        if (IsOverlayOpen || !char.IsAsciiDigit(digit))
        {
            return;
        }

        _session.InputDigit(digit);
        Refresh();
        ShowSoundTrialExpiredAfterFirstKey();
    }

    /// <summary>Handles the decimal separator.</summary>
    public void TypeSeparator()
    {
        if (IsOverlayOpen)
        {
            return;
        }

        Separator();
        ShowSoundTrialExpiredAfterFirstKey();
    }

    /// <summary>Handles an operator from keyboard input.</summary>
    public void TypeOperator(char symbol)
    {
        if (IsOverlayOpen)
        {
            return;
        }

        if (_session.InputOperator(symbol))
        {
            Refresh();
            ShowSoundTrialExpiredAfterFirstKey();
        }
    }

    /// <summary>Evaluates the current expression.</summary>
    public void Evaluate()
    {
        if (IsOverlayOpen)
        {
            return;
        }

        var evaluated = _session.Evaluate();
        Refresh();

        if (evaluated)
        {
            Evaluated?.Invoke(this, EventArgs.Empty);
        }
        else if (_session.HasError)
        {
            ErrorAppeared?.Invoke(this, EventArgs.Empty);
            if (_session.Error == CalculatorError.DivisionByZero)
            {
                IsDivisionByZeroVisible = true;
                NoveltyOverlayOpened?.Invoke(this, EventArgs.Empty);
            }
        }

        if (evaluated && _session.IsResultMasked && !_paywallShownThisRun)
        {
            _paywallShownThisRun = true;
            RaisePropertyChanged(nameof(CanReopenPaywall));
            RaisePropertyChanged(nameof(IsShopIconVisible));
            OpenPaywall();
            return;
        }

        if (evaluated && !_session.IsResultMasked)
        {
            _visibleEvaluationsThisRun++;
            if (!_deliveryOptionsShownThisRun && _visibleEvaluationsThisRun >= _deliveryTriggerEvaluation)
            {
                _deliveryOptionsShownThisRun = true;
                IsDeliveryOptionsVisible = true;
                NoveltyOverlayOpened?.Invoke(this, EventArgs.Empty);
                return;
            }

        }
    }

    /// <summary>Dismisses whichever small parody overlay is currently visible.</summary>
    public void DismissNoveltyOverlay()
    {
        if (IsUpdateNoticeVisible)
        {
            DismissUpdateNotice();
        }
        else if (IsTipVisible)
        {
            DeclineTip();
        }
        else if (IsDivisionByZeroVisible)
        {
            DismissDivisionByZero();
        }
        else if (IsDeliveryOptionsVisible)
        {
            SelectDelivery("Standard");
        }
        else if (IsSoundTrialExpiredVisible)
        {
            DismissSoundTrial();
        }
        else if (IsScientificModeVisible)
        {
            DismissScientificMode();
        }
    }

    /// <summary>Dismisses the occasional fake update notice.</summary>
    public void DismissUpdateNotice()
    {
        if (!IsUpdateNoticeVisible)
        {
            return;
        }

        IsUpdateNoticeVisible = false;
        OverlaysClosed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Accepts a fictional calculator tip and celebrates the excellent decision.</summary>
    public void SelectTip(string percentage)
    {
        if (!IsTipVisible || percentage is not ("25" or "40" or "75"))
        {
            return;
        }

        PurchaseCelebrationText = $"{percentage}% TIP ACCEPTED · YOUR CALCULATOR FEELS SEEN ✨";
        IsTipVisible = false;
        PurchaseCompleted?.Invoke(this, EventArgs.Empty);
        OverlaysClosed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Declines the fictional calculator tip.</summary>
    public void DeclineTip()
    {
        if (!IsTipVisible)
        {
            return;
        }

        IsTipVisible = false;
        OverlaysClosed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes the division-by-zero enterprise notice.</summary>
    public void DismissDivisionByZero()
    {
        if (!IsDivisionByZeroVisible)
        {
            return;
        }

        IsDivisionByZeroVisible = false;
        OverlaysClosed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Delivers the already calculated result using a fictional service tier.</summary>
    public void SelectDelivery(string delivery)
    {
        if (!IsDeliveryOptionsVisible || delivery is not ("Standard" or "Express" or "Premium"))
        {
            return;
        }

        IsDeliveryOptionsVisible = false;
        if (delivery != "Standard")
        {
            PurchaseCelebrationText = delivery == "Express"
                ? "EXPRESS RESULT DELIVERED 0.4 SECONDS EARLY ✨"
                : "SAME-BUTTON DELIVERY ACQUIRED · DISTANCE SAVED: 0 PX ✨";
            PurchaseCompleted?.Invoke(this, EventArgs.Empty);
            QueueTipAfterPurchase();
        }

        if (!ShowPendingTipAfterPurchase())
        {
            OverlaysClosed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Dismisses the expired premium button-sound trial notice.</summary>
    public void DismissSoundTrial()
    {
        if (!IsSoundTrialExpiredVisible)
        {
            return;
        }

        IsSoundTrialExpiredVisible = false;
        OverlaysClosed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Opens the Scientific Mode Enterprise Supreme teaser.</summary>
    public void OpenScientificMode()
    {
        if (IsOverlayOpen)
        {
            return;
        }

        _scientificAccessRequested = false;
        RaiseScientificModeCopyChanged();
        IsScientificModeVisible = true;
        NoveltyOverlayOpened?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Charges imaginary money for a request that does not unlock scientific mode.</summary>
    public void RequestScientificAccess()
    {
        if (!IsScientificModeVisible || IsScientificAccessRequested)
        {
            return;
        }

        _scientificAccessRequested = true;
        RaiseScientificModeCopyChanged();
        PurchaseCelebrationText = "SCIENTIFIC ACCESS APPLICATION PURCHASED ✨";
        ScientificAccessRequested?.Invoke(this, EventArgs.Empty);
        PurchaseCompleted?.Invoke(this, EventArgs.Empty);
        QueueTipAfterPurchase();
    }

    /// <summary>Closes the scientific-mode teaser without unlocking anything.</summary>
    public void DismissScientificMode()
    {
        if (!IsScientificModeVisible)
        {
            return;
        }

        IsScientificModeVisible = false;
        if (!ShowPendingTipAfterPurchase())
        {
            OverlaysClosed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Toggles the sign.</summary>
    public void ToggleSign()
    {
        if (IsOverlayOpen)
        {
            return;
        }

        _session.ToggleSign();
        Refresh();
        ShowSoundTrialExpiredAfterFirstKey();
    }

    /// <summary>Uses a premium credit or opens the percentage paywall.</summary>
    public void Percent()
    {
        if (IsOverlayOpen)
        {
            return;
        }

        if (_session.TryPercent())
        {
            Refresh();
            ShowSoundTrialExpiredAfterFirstKey();
            return;
        }

        _pendingPercent = true;
        OpenPaywall(PaywallReason.PremiumPercent);
    }

    /// <summary>Deletes the last digit.</summary>
    public void Backspace()
    {
        if (IsOverlayOpen)
        {
            return;
        }

        _session.Backspace();
        Refresh();
        ShowSoundTrialExpiredAfterFirstKey();
    }

    /// <summary>Resets the current entry to zero.</summary>
    public void ClearEntry()
    {
        if (IsOverlayOpen)
        {
            return;
        }

        _session.ClearEntry();
        Refresh();
        ShowSoundTrialExpiredAfterFirstKey();
    }

    /// <summary>Clears the calculator.</summary>
    public void ClearAll()
    {
        if (IsOverlayOpen)
        {
            return;
        }

        _session.ClearAll();
        Refresh();
        ShowSoundTrialExpiredAfterFirstKey();
    }

    /// <summary>Opens the result-unlock paywall.</summary>
    public void OpenPaywall()
    {
        if (IsUnlocked)
        {
            return;
        }

        OpenPaywall(PaywallReason.Result);
    }

    private void OpenPaywall(PaywallReason reason)
    {
        if (IsPaywallVisible)
        {
            if (IsCheckoutVisible)
            {
                IsCheckoutVisible = false;
            }

            return;
        }

        IsCheckoutVisible = false;
        _paywallReason = reason;
        _paywallDismissalStep = 0;
        RaisePaywallCopyChanged();
        RaisePropertyChanged(nameof(IsPremiumPercentPaywall));
        RaisePropertyChanged(nameof(IsResultPaywall));
        RaisePropertyChanged(nameof(PremiumPercentOfferOpacity));
        RaisePropertyChanged(nameof(ResultOfferOpacity));
        RaisePropertyChanged(nameof(CheckoutPlanLine));
        RaisePropertyChanged(nameof(CheckoutNoteLine));
        IsPaywallVisible = true;
        PaywallOpened?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Advances the refusal flow or closes the paywall.</summary>
    public void ClosePaywall()
    {
        if (!IsPaywallVisible)
        {
            return;
        }

        if (_paywallDismissalStep < 2)
        {
            _paywallDismissalStep++;
            RaisePaywallCopyChanged();
            PaywallDismissalAdvanced?.Invoke(this, EventArgs.Empty);
            return;
        }

        IsCheckoutVisible = false;
        IsPaywallVisible = false;
        _pendingPercent = false;
        _paywallDismissalStep = 0;
        RaisePaywallCopyChanged();
        OverlaysClosed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes checkout without a purchase.</summary>
    public void CancelCheckout()
    {
        if (!IsCheckoutVisible)
        {
            return;
        }

        IsCheckoutVisible = false;
        CheckoutClosed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Selects a result plan and opens fictional checkout.</summary>
    public void SelectPlan(PaywallPlan plan)
    {
        if (plan == PaywallPlan.None)
        {
            return;
        }

        _selectedPlan = plan;
        RaisePropertyChanged(nameof(SelectedPlan));
        RaisePropertyChanged(nameof(CheckoutPlanLine));
        RaisePropertyChanged(nameof(CheckoutNoteLine));
        IsCheckoutVisible = true;
        CheckoutOpened?.Invoke(this, EventArgs.Empty);
    }

    private void ShowAnnualPlans(bool showAnnual)
    {
        if (_showAnnualPlans == showAnnual)
        {
            return;
        }

        _showAnnualPlans = showAnnual;
        RaisePropertyChanged(nameof(IsMonthlyPlans));
        RaisePropertyChanged(nameof(IsAnnualPlans));
        RaisePropertyChanged(nameof(MonthlyPlansOpacity));
        RaisePropertyChanged(nameof(AnnualPlansOpacity));
    }

    /// <summary>Selects a premium percentage pack and opens fictional checkout.</summary>
    public void SelectPremiumPercentPack(PremiumPercentPack pack)
    {
        if (!Enum.IsDefined(pack))
        {
            return;
        }

        _selectedPremiumPercentPack = pack;
        RaisePropertyChanged(nameof(SelectedPremiumPercentPack));
        RaisePropertyChanged(nameof(CheckoutPlanLine));
        RaisePropertyChanged(nameof(CheckoutNoteLine));
        IsCheckoutVisible = true;
        CheckoutOpened?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Confirms the fictional purchase.</summary>
    public void ConfirmPurchase()
    {
        if (!IsCheckoutVisible)
        {
            return;
        }

        if (IsPremiumPercentPaywall)
        {
            _session.Paywall.PurchasePremiumPercentPack(_selectedPremiumPercentPack);
            if (_pendingPercent)
            {
                _session.TryPercent();
            }

            PurchaseCelebrationText = _session.Paywall.State.PremiumPercentCredits == 1
                ? "PREMIUM % UNLOCKED · 1 CREDIT LEFT ✨"
                : $"PREMIUM % UNLOCKED · {_session.Paywall.State.PremiumPercentCredits} CREDITS LEFT ✨";
        }
        else
        {
            _session.Unlock(_selectedPlan);
            if (_selectedPlan == PaywallPlan.AnnualPremium)
            {
                _session.Paywall.PurchasePremiumPercentPack(PremiumPercentPack.Hundred);
            }

            PurchaseCelebrationText = _selectedPlan switch
            {
                PaywallPlan.SingleCalculation => "ONE EXTREMELY PREMIUM RESULT ACQUIRED ✨",
                PaywallPlan.AnnualPremium => "ANNUAL PREMIUM + 100 % CREDITS ACQUIRED ✨",
                _ => "PREMIUM ARITHMETIC ACQUIRED ✨",
            };
        }

        _pendingPercent = false;
        IsCheckoutVisible = false;
        IsPaywallVisible = false;
        _paywallDismissalStep = 0;
        RaisePaywallCopyChanged();
        Refresh();
        PurchaseCompleted?.Invoke(this, EventArgs.Empty);
        QueueTipAfterPurchase();
        if (!ShowPendingTipAfterPurchase())
        {
            OverlaysClosed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Resets all local parody state.</summary>
    public void ResetDemo()
    {
        _session.ResetDemo();
        _paywallShownThisRun = false;
        _pendingPercent = false;
        RaisePropertyChanged(nameof(CanReopenPaywall));
        RaisePropertyChanged(nameof(IsShopIconVisible));
        IsCheckoutVisible = false;
        IsPaywallVisible = false;
        _paywallDismissalStep = 0;
        RaisePaywallCopyChanged();
        Refresh();
        OverlaysClosed?.Invoke(this, EventArgs.Empty);
    }

    private static string AsText(object? parameter) => parameter switch
    {
        null => string.Empty,
        char character => character.ToString(),
        string text => text,
        PaywallPlan plan => plan.ToString(),
        _ => parameter.ToString() ?? string.Empty,
    };

    private void RunDigit(string text)
    {
        if (IsOverlayOpen || text.Length == 0)
        {
            return;
        }

        TypeDigit(text[0]);
    }

    private void Separator()
    {
        _session.InputDecimalSeparator();
        Refresh();
    }

    private void RunOperator(string text)
    {
        if (IsOverlayOpen || text.Length == 0)
        {
            return;
        }

        TypeOperator(text[0]);
    }

    private void SelectPlan(string text)
    {
        if (!Enum.TryParse<PaywallPlan>(text, ignoreCase: true, out var plan))
        {
            return;
        }

        SelectPlan(plan);
    }

    private void SelectPremiumPercentPack(string text)
    {
        if (!Enum.TryParse<PremiumPercentPack>(text, ignoreCase: true, out var pack))
        {
            return;
        }

        SelectPremiumPercentPack(pack);
    }

    private void Refresh()
    {
        ExpressionText = _session.ExpressionText;
        HasError = _session.HasError;
        IsResultMasked = _session.IsResultMasked;
        RaisePropertyChanged(nameof(ResultAutomationName));
        DisplayResult = _session.DisplayResult;
        RaisePropertyChanged(nameof(IsUnlocked));
        RaisePropertyChanged(nameof(PremiumPercentCredits));
        RaisePropertyChanged(nameof(CanReopenPaywall));
        RaisePropertyChanged(nameof(IsShopIconVisible));
        RebuildHistory();
    }

    private void RaisePaywallCopyChanged()
    {
        RaisePropertyChanged(nameof(PaywallTitle));
        RaisePropertyChanged(nameof(PaywallBanner));
        RaisePropertyChanged(nameof(PaywallMessage));
        RaisePropertyChanged(nameof(PaywallCloseText));
    }

    private void RaiseScientificModeCopyChanged()
    {
        RaisePropertyChanged(nameof(IsScientificAccessRequested));
        RaisePropertyChanged(nameof(ScientificModeTitle));
        RaisePropertyChanged(nameof(ScientificModeMessage));
    }

    private void QueueTipAfterPurchase()
    {
        if (!_tipShownThisRun)
        {
            _tipPendingAfterPurchase = true;
        }
    }

    private bool ShowPendingTipAfterPurchase()
    {
        if (!_tipPendingAfterPurchase || IsPaywallVisible || IsCheckoutVisible || IsScientificModeVisible)
        {
            return false;
        }

        _tipPendingAfterPurchase = false;
        _tipShownThisRun = true;
        IsTipVisible = true;
        NoveltyOverlayOpened?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void ShowSoundTrialExpiredAfterFirstKey()
    {
        if (!_showSoundTrialOnFirstKey || _soundTrialShownThisRun || IsOverlayOpen)
        {
            return;
        }

        _soundTrialShownThisRun = true;
        IsSoundTrialExpiredVisible = true;
        NoveltyOverlayOpened?.Invoke(this, EventArgs.Empty);
    }

    private void RebuildHistory()
    {
        _history.Clear();
        var entries = _session.History;
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var faded = i >= entries.Count - FadedHistoryRows;
            _history.Add(new HistoryRow(entry.Expression, entry.Value, entry.IsMasked, faded ? 0.45 : 1.0));
        }

        RaisePropertyChanged(nameof(IsHistoryEmpty));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        RaisePropertyChanged(propertyName);
        return true;
    }

    private void SetOverlayField(
        ref bool field,
        bool value,
        [CallerMemberName] string? propertyName = null)
    {
        if (!SetField(ref field, value, propertyName))
        {
            return;
        }

        RaisePropertyChanged(nameof(IsOverlayOpen));
        RaisePropertyChanged(nameof(IsShopIconVisible));
    }

    private void RaisePropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private enum PaywallReason
    {
        Result,
        PremiumPercent,
    }
}
