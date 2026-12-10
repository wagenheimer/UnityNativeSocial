// Game Center bridge of Native Social. Unity 6000.7 removed its own GameCenter implementation, so GameKit is called
// directly. iOS: compiled by Xcode (see the .meta). macOS: compiled by GameCenterMacPluginBuildStep.
// Written to work with and without ARC. Every callback runs on the main thread.
#import <Foundation/Foundation.h>
#import <GameKit/GameKit.h>
#if TARGET_OS_OSX
#import <AppKit/AppKit.h>
#else
#import <UIKit/UIKit.h>
#endif

typedef void (*NSGKCallback)(int request, int success, const char *payload);

static NSMutableArray<NSNumber *> *nsgkPendingAuth = nil;
static NSGKCallback nsgkAuthCallback = NULL;
static BOOL nsgkAuthStarted = NO;
static BOOL nsgkAuthRunning = NO;

static void NSGKReply(int request, NSGKCallback callback, BOOL success, NSString *payload)
{
    if (callback == NULL) return;
    callback(request, success ? 1 : 0, payload != nil ? [payload UTF8String] : "");
}

static void NSGKReplyOnMain(int request, NSGKCallback callback, NSError *error)
{
    NSString *message = error != nil ? [NSString stringWithFormat:@"%@ (%ld)", error.localizedDescription, (long)error.code] : nil;
    dispatch_async(dispatch_get_main_queue(), ^{ NSGKReply(request, callback, message == nil, message); });
}

static void NSGKFinishAuth(NSString *error)
{
    GKLocalPlayer *player = [GKLocalPlayer localPlayer];
    BOOL success = player.isAuthenticated;
    // Success payload: "<player id>\t<display name>".
    NSString *payload = success
        ? [NSString stringWithFormat:@"%@\t%@", player.gamePlayerID, player.displayName]
        : error;

    NSArray<NSNumber *> *requests = [NSArray arrayWithArray:nsgkPendingAuth];
    [nsgkPendingAuth removeAllObjects];
    for (NSNumber *request in requests) NSGKReply([request intValue], nsgkAuthCallback, success, payload);
}

#if TARGET_OS_OSX
static void NSGKPresent(NSViewController *controller)
{
    GKDialogController *dialog = [GKDialogController sharedDialogController];
    dialog.parentWindow = [NSApp mainWindow] != nil ? [NSApp mainWindow] : [[NSApp windows] firstObject];
    [dialog presentViewController:(NSViewController<GKViewController> *)controller];
}
#else
static void NSGKPresent(UIViewController *controller)
{
    UIViewController *top = nil;
    for (UIScene *scene in [UIApplication sharedApplication].connectedScenes)
    {
        if (![scene isKindOfClass:[UIWindowScene class]]) continue;
        for (UIWindow *window in ((UIWindowScene *)scene).windows)
            if (window.isKeyWindow || top == nil) top = window.rootViewController;
    }

    while (top.presentedViewController != nil) top = top.presentedViewController;
    [top presentViewController:controller animated:YES completion:nil];
}
#endif

@interface NSGKDismisser : NSObject <GKGameCenterControllerDelegate>
@end

@implementation NSGKDismisser
- (void)gameCenterViewControllerDidFinish:(GKGameCenterViewController *)controller
{
#if TARGET_OS_OSX
    [[GKDialogController sharedDialogController] dismiss:self];
#else
    [controller dismissViewControllerAnimated:YES completion:nil];
#endif
}
@end

extern "C" int NSGK_IsAuthenticated(void)
{
    return [GKLocalPlayer localPlayer].isAuthenticated ? 1 : 0;
}

extern "C" void NSGK_Authenticate(int request, NSGKCallback callback)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (nsgkPendingAuth == nil) nsgkPendingAuth = [[NSMutableArray alloc] init];
        nsgkAuthCallback = callback;
        [nsgkPendingAuth addObject:@(request)];

        // The handler is set only once: GameKit calls it again by itself when the player changes.
        if (nsgkAuthStarted)
        {
            if (!nsgkAuthRunning) NSGKFinishAuth(@"Game Center sign-in was not completed.");
            return;
        }

        nsgkAuthStarted = YES;
        nsgkAuthRunning = YES;
#if TARGET_OS_OSX
        [GKLocalPlayer localPlayer].authenticateHandler = ^(NSViewController *controller, NSError *error) {
#else
        [GKLocalPlayer localPlayer].authenticateHandler = ^(UIViewController *controller, NSError *error) {
#endif
            if (controller != nil)
            {
                NSGKPresent(controller);
                return;
            }

            nsgkAuthRunning = NO;
            NSGKFinishAuth(error.localizedDescription);
        };
    });
}

extern "C" void NSGK_ReportAchievement(const char *identifier, double percent, int request, NSGKCallback callback)
{
    NSString *achievementId = [NSString stringWithUTF8String:identifier];
    dispatch_async(dispatch_get_main_queue(), ^{
        GKAchievement *achievement = [[GKAchievement alloc] initWithIdentifier:achievementId];
        achievement.percentComplete = percent;
        achievement.showsCompletionBanner = YES;
        [GKAchievement reportAchievements:@[ achievement ] withCompletionHandler:^(NSError *error) {
            NSGKReplyOnMain(request, callback, error);
        }];
    });
}

extern "C" void NSGK_SubmitScore(const char *leaderboard, long long score, int request, NSGKCallback callback)
{
    NSString *leaderboardId = [NSString stringWithUTF8String:leaderboard];
    dispatch_async(dispatch_get_main_queue(), ^{
        if (@available(iOS 14.0, tvOS 14.0, macOS 11.0, *))
        {
            [GKLeaderboard submitScore:(NSInteger)score
                               context:0
                                player:[GKLocalPlayer localPlayer]
                        leaderboardIDs:@[ leaderboardId ]
                     completionHandler:^(NSError *error) { NSGKReplyOnMain(request, callback, error); }];
        }
        else
        {
            NSGKReply(request, callback, NO, @"Leaderboards need iOS 14 / macOS 11.");
        }
    });
}

extern "C" void NSGK_ShowDashboard(int leaderboards)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        static NSGKDismisser *dismisser = nil;
        if (dismisser == nil) dismisser = [[NSGKDismisser alloc] init];

        GKGameCenterViewController *controller = [[GKGameCenterViewController alloc]
            initWithState:leaderboards ? GKGameCenterViewControllerStateLeaderboards : GKGameCenterViewControllerStateAchievements];
        controller.gameCenterDelegate = dismisser;
        NSGKPresent(controller);
    });
}
