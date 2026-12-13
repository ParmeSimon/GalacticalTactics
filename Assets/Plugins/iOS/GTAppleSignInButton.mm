// Bouton officiel « Se connecter avec Apple » (ASAuthorizationAppleIDButton), posé par-dessus la vue Unity.
// Le texte est fourni et traduit par iOS ; le style suit exactement les règles d'Apple.
// Un toucher envoie le message "OnAppleButtonPressed" à l'objet Unity "AuthService".

#import <UIKit/UIKit.h>
#import <AuthenticationServices/AuthenticationServices.h>
#include "UnityInterface.h" // UnityGetGLViewController, UnitySendMessage (liaison C)

API_AVAILABLE(ios(13.0))
@interface GTAppleButtonTarget : NSObject
- (void)pressed:(id)sender;
@end

@implementation GTAppleButtonTarget
- (void)pressed:(id)sender
{
    UnitySendMessage("AuthService", "OnAppleButtonPressed", "");
}
@end

static UIView* gtButton = nil;
static id gtTarget = nil;

extern "C"
{
    // x, y, w, h : rectangle en pixels Unity (origine en bas à gauche) ; screenW/H : taille de l'écran Unity en pixels.
    // style : 0 = noir, 1 = blanc, 2 = blanc avec contour.
    void GT_ShowAppleButton(float x, float y, float w, float h, float screenW, float screenH, int style, float cornerRadius)
    {
        if (@available(iOS 13.0, *))
        {
            UIView* root = UnityGetGLViewController().view;
            if (gtButton == nil)
            {
                ASAuthorizationAppleIDButtonStyle s = style == 1 ? ASAuthorizationAppleIDButtonStyleWhite
                                                    : style == 2 ? ASAuthorizationAppleIDButtonStyleWhiteOutline
                                                                 : ASAuthorizationAppleIDButtonStyleBlack;
                ASAuthorizationAppleIDButton* b =
                    [ASAuthorizationAppleIDButton buttonWithType:ASAuthorizationAppleIDButtonTypeSignIn style:s];
                gtTarget = [GTAppleButtonTarget new];
                [b addTarget:gtTarget action:@selector(pressed:) forControlEvents:UIControlEventTouchUpInside];
                gtButton = b;
                [root addSubview:b];
            }
            // Pixels Unity -> points iOS.
            CGFloat sx = root.bounds.size.width / screenW;
            CGFloat sy = root.bounds.size.height / screenH;
            gtButton.frame = CGRectMake(x * sx, (screenH - y - h) * sy, w * sx, h * sy);
            ((ASAuthorizationAppleIDButton*)gtButton).cornerRadius = cornerRadius;
            gtButton.hidden = NO;
        }
    }

    void GT_SetAppleButtonEnabled(int enabled)
    {
        if (gtButton == nil) return;
        ((UIControl*)gtButton).enabled = enabled != 0;
        gtButton.alpha = enabled ? 1.0 : 0.5;
    }

    void GT_HideAppleButton()
    {
        if (gtButton == nil) return;
        [gtButton removeFromSuperview];
        gtButton = nil;
        gtTarget = nil;
    }
}
