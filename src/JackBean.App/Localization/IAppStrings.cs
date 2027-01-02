using JackBean.Domain.Notes;
using JackBean.Domain.Tips;
namespace JackBean.App.Localization;

/// <summary>
/// 화면 문구 (한국어가 기준, 영어 필수 — localization.md). 새 문구는 이 인터페이스 → 한국어 → 영어 순으로 모두 더한다.
/// 빠뜨리면 컴파일 오류라서 번역 누락이 CI 전에 막힌다. 이름은 PascalCase에 화면 이름을 접두어로 붙인다.
/// </summary>
public interface IAppStrings
{
    string AboutClose { get; }
    string SettingsFontSizeHint { get; }
    string SettingsWindowTitle(string appName);
    string UpdateChecking { get; }
    string AboutOpenSourceLicenses { get; }
    string AboutRepository { get; }
    string AboutVersion(string version, int build);
    string FontDefaultOption(string name);
    string FontSearchHint { get; }
    string LanguageSystemShort { get; }
    string LicensesNote { get; }
    string LicensesProject { get; }
    string LicensesTitle { get; }
    string PaletteAmber { get; }
    string PaletteHighContrast { get; }
    string PaletteRose { get; }
    string PaletteSaturn { get; }
    string PaletteSlate { get; }
    string PaletteTeal { get; }
    string SettingsFont { get; }
    string SettingsFontSize { get; }
    string SettingsLanguage { get; }
    string SettingsMode { get; }
    string SettingsModeSystem { get; }
    string SettingsPalette { get; }
    string SettingsSectionAppearance { get; }
    string ThemeDark { get; }
    string ThemeLight { get; }
    string UpdateAvailableBody(string appName, string current, string latest);
    string UpdateAvailableTitle { get; }
    string UpdateBubble(string latest);
    string UpdateDetails { get; }
    string UpdateBusyBody { get; }
    string UpdateBusyTitle { get; }
    string UpdateCancel { get; }
    string UpdateCheckButton { get; }
    string UpdateCheckFailedTitle { get; }
    string UpdateDownloadProgress(string received, string total);
    string UpdateDownloading { get; }
    string UpdateErrorChecksum { get; }
    string UpdateErrorGeneric { get; }
    string UpdateErrorInstall { get; }
    string UpdateErrorNetwork { get; }
    string UpdateFailedTitle { get; }
    string UpdateLater { get; }
    string UpdateLinuxInstallBody(string appName);
    string UpdateLinuxInstallTitle { get; }
    string UpdateMacosOpenedBody(string appName);
    string UpdateMacosOpenedTitle { get; }
    string UpdateNow { get; }
    string UpdateOpenReleasePage { get; }
    string UpdateQuitAndInstall { get; }
    string UpdateQuitApp(string appName);
    string UpdateReleaseNotes { get; }
    string UpdateMoreChanges(int count);
    string UpdateViewReleaseNotes { get; }
    string UpdateSkipVersion { get; }
    string UpdateUnavailableBody(string latest);
    string UpdateUnavailableTitle { get; }
    string UpdateUpToDateBody(string version);
    string UpdateUpToDateTitle { get; }
    string UpdateVerifying { get; }
    string UpdateWindowsInstallBody(string appName);
    string UpdateWindowsInstallTitle { get; }
    string CommonCancel { get; }
    string CommonConfirm { get; }
    string SettingsTooltip { get; }
    string AboutTooltip { get; }

    // macOS 앱 메뉴 (메뉴 막대의 앱 이름 메뉴) — macOS 표준 이름
    string MacMenuAbout(string app);
    string MacMenuSettings { get; }
    string MacMenuHide(string app);
    string MacMenuHideOthers { get; }
    string MacMenuShowAll { get; }
    string MacMenuQuit(string app);
    string AboutTagline { get; }
    string AboutDescription { get; }
    string DockDropHint { get; }
    string DockDropRelease { get; }
    string DropKindDrive { get; }
    string DropKindFolder { get; }
    string DropKindFile { get; }
    string DropKindMixed { get; }
    string DropKindMissing { get; }
    string DropSummary(string kind, int count);
    string DockMenuOpenWindow { get; }
    string DockMenuQuit { get; }
    string DockOpenedWith(string app);
    string DockOpenFailed(string error);
    string DockAppMissing(string app);
    string DockChooseTitle { get; }
    string DockChooseCancel { get; }
    string DockAlwaysOpen(string what);
    string DockSuggestExtension(string ext);
    string DockSuggestFolder { get; }
    string DockSuggestDrive { get; }
    string DockRuleSaved { get; }
    string DockRuleSaveFailed(string error);
    string SnackbarCopy { get; }
    string SnackbarCopied { get; }
    string SnackbarClose { get; }
    string ErrorUnexpected { get; }
    string PolicyWarningsFound { get; }
    string HomeRules { get; }
    string HomeApps { get; }
    string HomeWarnings { get; }
    string HomePolicyFile { get; }
    string HomeReload { get; }
    string HomeAsk { get; }
    string HomeEmpty { get; }
    string HomeOpenPolicyFile { get; }
    string HomeNoRules { get; }
    string HomeNoApps { get; }
    string HomeFallbackNote { get; }
    string HomeResetPolicy { get; }
    string HomeResetDone(string? backup);
    string HomeResetFailed(string error);
    string DockNoCommonApp { get; }
    string SnackbarOpenHome { get; }
    string HomeEditApps { get; }
    string AppsEditorTitle { get; }
    string AppsEditorList { get; }
    string AppsEditorAdd { get; }
    string AppsEditorNewApp { get; }
    string FieldAppId { get; }
    string FieldAppIdHint { get; }
    string FieldAppCommand { get; }
    string FieldAppCommandHint { get; }
    string FieldAppBrowse { get; }
    string FieldAppArgs { get; }
    string FieldAppArgsHint { get; }
    string AppArgsNoPath { get; }
    string AppSave { get; }
    string AppDelete { get; }
    string AppRevert { get; }
    string AppErrIdEmpty { get; }
    string AppErrIdInvalid { get; }
    string AppErrIdTaken { get; }
    string AppErrCommandEmpty { get; }
    string AppSaved(string id);
    string AppSaveFailed(string error);
    string AppDeleteTitle { get; }
    string AppDeleteConfirm(string id, int rules);
    string AppDeleted(string id);
    string AppDeleteFailed(string error);
    string AppDiscardConfirm { get; }
    string AppDiscard { get; }
    string HomeEditRules { get; }
    string RulesEditorTitle { get; }
    string RuleSectionDrive { get; }
    string RuleSectionFolder { get; }
    string RuleSectionFiles { get; }
    string RuleSectionDefault { get; }
    string RuleDescDrive { get; }
    string RuleDescFolder { get; }
    string RuleDescFiles { get; }
    string RuleDescDefault { get; }
    string RuleCount(int count, int max);
    string RuleAppsTitle(int count, int max);
    string RuleAppsAdd { get; }
    string RuleAppsNoneNote { get; }
    string RuleAppsOneNote { get; }
    string RuleAppsManyNote { get; }
    string RuleAppMoveUp { get; }
    string RuleAppMoveDown { get; }
    string RuleAppRemove { get; }
    string RuleAppMissing(string id);
    string RuleExtGroups { get; }
    string RuleExtList { get; }
    string RuleExtHint { get; }
    string RuleExtAdd { get; }
    string RuleExtNew { get; }
    string RuleExtEmpty { get; }
    string RuleDelete { get; }
    string RuleDeleteTitle { get; }
    string RuleDeleteConfirm(string name);
    string RuleErrNoExt { get; }
    string RuleErrExtTaken(string ext, string other);
    string RuleErrLimit { get; }
    string RuleErrTooMany { get; }
    string RuleErrUnknownApp(string id);
    string RuleSaved(string name);
    string RuleSaveFailed(string error);
    string RuleDeleted(string name);
    string RuleDeleteFailed(string error);
    string RuleAppsBrowse { get; }
    string RuleAppsBrowseTitle { get; }
    string RuleAppPending(string id);
    string SnackbarUndo { get; }
    string HomeUndo { get; }
    string PolicyUndone { get; }
    string PolicyUndoFailed(string error);
    string TrayHideDock { get; }
    string TrayShowDock { get; }
    string SettingsSectionBehavior { get; }
    string SettingsHotkey { get; }
    string SettingsHotkeyToggle(string combo);
    string SettingsHotkeyNote { get; }
    string SettingsPet { get; }
    string SettingsPetToggle { get; }
    string SettingsPetNote { get; }
    string PetBean { get; }
    string PetCat { get; }
    string PetBicolor { get; }
    string PetDog { get; }
    string PetPoodle { get; }
    string PetMenuChange { get; }
    string PetMenuPin { get; }
    /// <summary>가만히 있는 시간(분). 0 은 계속.</summary>
    string PetPinTime(int minutes);
    string SettingsPetPin { get; }
    string DockMenuUsePet { get; }
    string PetMenuUseDock { get; }
    string TrayHidePet { get; }
    string TrayShowPet { get; }
    string SettingsTips { get; }
    string SettingsTipsToggle { get; }
    string SettingsTipsNote { get; }
    string SettingsRecent { get; }
    string SettingsRecentToggle { get; }
    string SettingsRecentNote { get; }
    string RecentTitle { get; }
    string RecentEmpty { get; }
    string RecentClearAll { get; }
    string RecentRemove { get; }
    string RecentItemMissing { get; }
    string RecentOpenAgain(string app);
    /// <summary>시작할 때 독 옆에 보이는 사용 팁 한 줄.</summary>
    string Tip(TipId tip);
    string TipDontShowAgain { get; }
    string DockMenuShowTip { get; }
    string HotkeyFailed(string combo);
    string SettingsStartup { get; }
    string SettingsStartupToggle { get; }
    string SettingsStartupNote { get; }
    string StartupFailed(string error);
    string HomeSyncNow { get; }
    string SettingsSectionSync { get; }
    string SettingsSectionMemo { get; }
    string SettingsMemoFont { get; }
    string SettingsMemoFontSize { get; }
    string SettingsMemoFontSizeHint { get; }
    string SettingsMemoSample { get; }
    string FontSystemOption { get; }
    string SyncTitle { get; }
    string SyncDescription { get; }
    string SyncSignedInAs(string login);
    string SyncSignIn { get; }
    string SyncSignOut { get; }
    string SyncReauth { get; }
    string SyncNoSecureStore { get; }
    string SyncNotConfigured { get; }
    string SyncLoginWait { get; }
    string SyncOpenAgain { get; }
    string SyncLoginDone { get; }
    string SyncMoveTitle { get; }
    string SyncMoveNote(string repo);
    string SyncMove { get; }
    string SyncMoving { get; }
    string SyncMoved { get; }
    string SyncMoveFailed(string error);
    string SyncSkip { get; }
    string SyncSkipConfirm(string repo);
    string GitHubLoginTitle { get; }
    string GitHubLoginWait { get; }
    string GitHubLoginWaiting { get; }
    string GitHubOpenBrowser { get; }
    string GitHubCopyCode { get; }
    string GitHubTokenAdvanced { get; }
    string GitHubTokenHint { get; }
    string GitHubSignInButton { get; }
    string GitHubNoClientId { get; }
    string GitHubLoginFailed(string error);
    string SyncNow { get; }
    string SyncRunning { get; }
    string SyncNever { get; }
    string SyncLast(string when);
    string SyncDone(bool received, bool pushed);
    string SyncFailed(string error);
    string SyncConflicts(int count);
    string SyncNote(JackBean.Domain.Policy.MergeNote note);
    string SyncOsNote { get; }
    string ExtensionGroupName(string id);
    string ViewerFailed(string error);
    string EditorSave { get; }
    string EditorSaveAs { get; }
    string EditorDontSave { get; }
    string EditorUnsavedTitle { get; }
    string EditorUnsavedBody(string name);
    string EditorExternalChangedTitle { get; }
    string EditorExternalChangedBody { get; }
    string EditorOverwrite { get; }
    string EditorSaveFailed(string error);
    string EditorLoadFailed(string error);
    string EditorFind { get; }
    string EditorFindHint { get; }
    string EditorReplaceHint { get; }
    string EditorReplace { get; }
    string EditorReplaceAll { get; }
    string EditorMatchCase { get; }
    string EditorRegex { get; }
    string EditorPrevMatch { get; }
    string EditorNextMatch { get; }
    string EditorNoMatches { get; }
    string EditorMatchCount(int current, int total);
    string EditorWordWrap { get; }
    string EditorGoToLine { get; }
    string EditorGoToLineHint(int max);
    string EditorStatusPosition(int line, int column);
    string EditorStatusSelected(int count);
    string EditorHighlightOff { get; }
    string EditorSaveAsHint { get; }
    string EditorOverwriteExistingBody(string name);
    string EditorReadOnlyBinary { get; }
    string EditorUndo { get; }
    string EditorRedo { get; }
    string EditorMenuView { get; }
    string EditorCut { get; }
    string EditorCopy { get; }
    string EditorPaste { get; }
    string EditorGroupFile { get; }
    string EditorGroupEdit { get; }
    string EditorGroupFind { get; }
    string EditorScClose { get; }
    string EditorScSelectAll { get; }
    string EditorScDeleteLine { get; }
    string EditorTooLarge(string name);
    string PdfViewerFailed(string error);
    string ViewerOpenWithDefaultApp { get; }
    string HomeRestoreDefaults { get; }
    string RestoreDefaultsTitle { get; }
    string RestoreDefaultsBody(int rules, int apps);
    string RestoreDefaultsDone { get; }
    string RestoreDefaultsFailed(string error);
    string ArchiveCompressTitle { get; }
    string ArchiveExtract { get; }
    string ArchiveCompress { get; }
    string ArchiveBrowse { get; }
    string ArchiveItemCount(int count);
    string ArchiveZipName { get; }
    string ArchiveExtractTo { get; }
    string ArchiveSaveIn { get; }
    string ArchiveOpenFolder { get; }
    string ArchiveListingInfo(int files, int folders, string size);
    string ArchiveListTruncated(int max);
    string ArchiveBroken(string error);
    string ArchiveErrAlreadyExists(string name);
    string ArchiveErrUnsafe(string name);
    string ArchiveErrBadName { get; }
    string ArchiveErrNothing { get; }
    string ArchiveErrNoFolder { get; }
    string ArchiveFailed(string error);
    string ArchiveExtracting { get; }
    string ArchiveCompressing { get; }
    string ArchiveExtracted(string folder);
    string ArchiveCompressed(string zip);
    string VideoPlayerFailed(string error);
    string VideoPlayerHint { get; }
    string AudioPlayerFailed(string error);
    string AudioPlayerHint { get; }
    string HomeStatRules { get; }
    string HomeStatApps { get; }
    string HomeStatSync { get; }
    string HomeStatPolicy { get; }
    string HomeSyncOn { get; }
    string HomeSyncOff { get; }
    string HomeSyncNotYet { get; }
    string HomeRestoreDefaultsNote { get; }
    string HomePolicyModified(string when);
    string HomeSyncLast(string when);
    string HomeSyncStateOff { get; }
    string HomeSyncStateMove { get; }
    string HomeSyncStateNever { get; }
    string HomeSyncStateUpToDate { get; }
    string HomeSyncStateLocalChanged { get; }
    string HomeOtherFiles { get; }
    string HomeTargetFileType { get; }
    string HomeTargetAnyFolder { get; }
    string HomeTargetAnyDrive { get; }
    string HomeTargetAnyFile { get; }
    string HomeOsDefault { get; }
    string HomeBuiltIn { get; }
    string HomeOpenApp { get; }
    string HomeAppRuleCount(int count);
    string HomeAppUnused { get; }
    string HomeOpenAppPick(string app);
    string HomeAppsSummary(int total, int builtIn);
    string HomeOpenAppTip { get; }
    string CodeToolName { get; }
    string CodeStepAnalysis { get; }
    string CodeStepRecommend { get; }
    string CodeStepDiff { get; }
    string CodeStepApply { get; }
    string CodeAnalysisRunning { get; }
    string CodeAnalysisFailed { get; }
    string CodeAnalysisNoTypes { get; }
    string CodePrimaryBadge { get; }
    string CodePriority(int value);
    string CodeCompetitorsTitle { get; }
    string CodeCompetitorsBody(string names);
    string CodeScanStats(int count);
    string CodeScanTruncated { get; }
    string CodeSkippedDirs(string names);
    string CodeVariables { get; }
    string CodeViewRecommendation { get; }
    string CodePrimaryType { get; }
    string CodeProfileName { get; }
    string CodeProfileNameHelp { get; }
    string CodeNameEmpty { get; }
    string CodeNameTooLong(int max);
    string CodeNameInvalid { get; }
    string CodeExtRecommended { get; }
    string CodeExtOptional { get; }
    string CodeSettingsPatch { get; }
    string CodeSettingsCount(int count);
    string CodeNotes { get; }
    string CodeNothingToRecommend { get; }
    string CodeCompareSettings { get; }
    string CodeDiffLoading { get; }
    string CodeDiffFailed { get; }
    string CodeDiffNewFile { get; }
    string CodeDiffNoChange { get; }
    string CodeDiffComments { get; }
    string CodeDiffAdded(int count);
    string CodeDiffConflicts(int count);
    string CodeDiffUnchanged(int count);
    string CodeDiffReplace { get; }
    string CodeDiffReplaceAll { get; }
    string CodeDiffKeepAll { get; }
    string CodeDiffExisting { get; }
    string CodeDiffPatch { get; }
    string CodeDiffPreview { get; }
    string CodeApply { get; }
    string CodeStepProfile { get; }
    string CodeStepExtensions { get; }
    string CodeStepSettings { get; }
    string CodeNoExtensions { get; }
    string CodeLogProfileExists(string name);
    string CodeLogProfileCreating(string name);
    string CodeLogProfileCreated(string name);
    string CodeLogExtSkipped(string id);
    string CodeLogExtInstalling(string id);
    string CodeLogExtOk(string id);
    string CodeLogExtFailed(string id);
    string CodeLogCancelled { get; }
    string CodeSettingsWritten { get; }
    string CodeSettingsBackup(string path);
    string CodeSettingsUnchanged { get; }
    string CodeApplyDone { get; }
    string CodeApplyFailedStep(string step, string message);
    string CodeApplyRunning { get; }
    string CodeStop { get; }
    string CodeRetry { get; }
    string CodeBack { get; }
    string CodeOpenInVsCode { get; }
    string CodeOpenFailed(string message);
    string CodeOpened(string name);
    string CodeNotAFolder(string name);
    string CodeToolOff { get; }
    string CodeToolWindowsOnly { get; }
    string SettingsCodeSection { get; }
    string SettingsCodeToggle { get; }
    string SettingsCodeNote { get; }
    string SettingsCodePath { get; }
    string SettingsCodePathHint { get; }
    string SettingsCodeDetect { get; }
    string SettingsCodeBrowse { get; }
    string SettingsCodeCheck { get; }
    string SettingsCodeDetected(string path);
    string SettingsCodeNotFound { get; }
    string SettingsCodeCheckOk(string version);
    string SettingsCodeCheckFailed(string message);
    string CodeMultiDropFirstOnly(string name);
    string CodeQuickProfileMissing(string profile);
    string CodeNoTypesHint { get; }
    string CodeOpenDefault { get; }
    string CodeOpenedDefault { get; }
    string SettingsCodeRules { get; }
    string SettingsCodeRulesOpen { get; }
    string SettingsCodeRulesNote { get; }
    string SettingsCodeRulesFailed(string message);

    // 메모 칸·보드·알람
    string NoteQuickTitle { get; }
    string NoteQuickHint { get; }
    string NoteEmpty { get; }
    string NoteSaveFailed(string error);
    string NoteSave { get; }
    string NoteQuickKeys { get; }
    string NoteOpenBoard { get; }
    /// <summary>저장한 뒤 펫이 하는 말.</summary>
    string NoteKept { get; }
    string NoteNextAlarm(string when, string title);
    string NoteUntitled { get; }
    string NoteEditTitle { get; }
    string NoteTrash { get; }
    string NoteTrashed(string title);
    string NoteUnsavedTitle { get; }
    string NoteUnsavedBody { get; }
    string NoteDiscard { get; }
    string AlarmLabel { get; }
    string AlarmNone { get; }
    string AlarmInAnHour { get; }
    string AlarmThisEvening { get; }
    string AlarmTomorrowMorning { get; }
    /// <summary>알람 시각. 오늘이면 시각만, 내일이면 "내일", 그 밖에는 날짜를 붙인다.</summary>
    string AlarmTime(DateTimeOffset at, DateTimeOffset now);
    string AlarmConfirm { get; }
    string AlarmSnooze { get; }
    string BoardTitle { get; }
    string BoardNew { get; }
    string BoardWrite { get; }
    string BoardWriteHint { get; }
    string BoardKeywords { get; }
    string BoardKeywordCount(string keyword, int count);
    string BoardAddKeyword { get; }
    string BoardRemoveKeyword(string keyword);
    string BoardUnbookmark { get; }
    string BoardToFront { get; }
    string BoardFronted(string title);
    string BoardEdit { get; }
    string BoardSaved { get; }
    string BoardJoined(string title);
    string BoardNoSimilar { get; }
    string NoteSaveNew { get; }
    string NoteSimilar { get; }
    string NoteJoin { get; }
    string NoteJoinedSay { get; }

    /// <summary>메모를 마지막으로 고친 때: 방금 · 5분 전 · 2시간 전 · 어제 · 4일 전 · 2달 전 · 1년 전.</summary>
    string NoteWhen(DateTimeOffset updated, DateTimeOffset now);
    string BoardThisPcOnly { get; }
    string MemoSyncTitle { get; }
    string MemoSyncDescription { get; }
    string MemoSyncConsentName { get; }
    string MemoSyncSignInAgain { get; }
    string MemoSyncFailedShort { get; }
    string MemoSyncNotYet { get; }
    string MemoSyncAuto { get; }
    string MemoSyncAutoHint { get; }
    string MemoImport { get; }
    string MemoImportNote { get; }
    string MemoSyncPending(int count);
    string MemoSyncUpToDate(string when);
    string MemoSyncUpdateRequired(string version);
    string MemoSyncConflicts(int count);
    string MemoImported(int count);
    string MemoImportFailed(string error);
    string BoardBookmark { get; }
    string BoardGroup(NoteGroup group);
    string BoardEmpty { get; }
    string BoardEmptyHint { get; }
}
