// Plugin iOS des clips Gomies : feuille de partage (UIActivityViewController) et
// encodeur MP4 H.264 (AVAssetWriter). Compilé avec ARC (-fobjc-arc, voir le .meta).
// Côté C# : IosShareSheet et IosMp4Encoder (Gomies.Clips).
#import <UIKit/UIKit.h>
#import <AVFoundation/AVFoundation.h>
#import <CoreVideo/CoreVideo.h>
#include <unistd.h>

// fournis par le projet Xcode d'Unity (UnityInterface.h), liaison C
extern "C" UIViewController* UnityGetGLViewController(void);
extern "C" void UnitySendMessage(const char* obj, const char* method, const char* msg);

static NSString* GomiesStr(const char* s) { return s ? [NSString stringWithUTF8String:s] : @""; }

// ---------------------------------------------------------------- partage

extern "C" void _GomiesShare(const char* path, const char* text, const char* url, const char* callbackObject)
{
    NSString* cb = GomiesStr(callbackObject);
    NSString* t = GomiesStr(text);
    NSString* p = GomiesStr(path);
    NSString* u = GomiesStr(url);
    NSMutableArray* items = [NSMutableArray array];
    if (t.length > 0) [items addObject:t];
    if (p.length > 0 && [[NSFileManager defaultManager] fileExistsAtPath:p]) [items addObject:[NSURL fileURLWithPath:p]];
    if (u.length > 0 && ![t containsString:u])
    {
        NSURL* link = [NSURL URLWithString:u];
        if (link) [items addObject:link];
    }

    dispatch_async(dispatch_get_main_queue(), ^{
        UIViewController* root = UnityGetGLViewController();
        if (root == nil || items.count == 0)
        {
            UnitySendMessage(cb.UTF8String, "OnShareResult", "failed");
            return;
        }
        UIActivityViewController* vc = [[UIActivityViewController alloc] initWithActivityItems:items applicationActivities:nil];
        vc.completionWithItemsHandler = ^(UIActivityType type, BOOL completed, NSArray* returned, NSError* error) {
            UnitySendMessage(cb.UTF8String, "OnShareResult", completed ? "shared" : (error ? "failed" : "cancelled"));
        };
        UIPopoverPresentationController* pop = vc.popoverPresentationController; // iPad
        if (pop)
        {
            CGRect b = root.view.bounds;
            pop.sourceView = root.view;
            pop.sourceRect = CGRectMake(CGRectGetMidX(b), CGRectGetMaxY(b) - 120, 1, 1);
            pop.permittedArrowDirections = 0;
        }
        [root presentViewController:vc animated:YES completion:nil];
    });
}

// ---------------------------------------------------------------- MP4

@interface GomiesMp4Writer : NSObject
@property (nonatomic, strong) AVAssetWriter* writer;
@property (nonatomic, strong) AVAssetWriterInput* input;
@property (nonatomic, strong) AVAssetWriterInputPixelBufferAdaptor* adaptor;
@property (nonatomic) int width;
@property (nonatomic) int height;
@property (nonatomic) int fps;
@end

@implementation GomiesMp4Writer
@end

extern "C" void* _GomiesMp4Begin(const char* path, int width, int height, int fps, int bitrate)
{
    NSString* p = GomiesStr(path);
    [[NSFileManager defaultManager] removeItemAtPath:p error:nil];
    NSError* err = nil;
    AVAssetWriter* writer = [AVAssetWriter assetWriterWithURL:[NSURL fileURLWithPath:p] fileType:AVFileTypeMPEG4 error:&err];
    if (writer == nil) { NSLog(@"[GomiesClips] AVAssetWriter: %@", err); return NULL; }

    NSDictionary* settings = @{
        AVVideoCodecKey: AVVideoCodecTypeH264,
        AVVideoWidthKey: @(width),
        AVVideoHeightKey: @(height),
        AVVideoCompressionPropertiesKey: @{
            AVVideoAverageBitRateKey: @(bitrate),
            AVVideoMaxKeyFrameIntervalKey: @(fps),
            AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel,
        },
    };
    AVAssetWriterInput* input = [AVAssetWriterInput assetWriterInputWithMediaType:AVMediaTypeVideo outputSettings:settings];
    input.expectsMediaDataInRealTime = NO;
    NSDictionary* attrs = @{
        (NSString*)kCVPixelBufferPixelFormatTypeKey: @(kCVPixelFormatType_32BGRA),
        (NSString*)kCVPixelBufferWidthKey: @(width),
        (NSString*)kCVPixelBufferHeightKey: @(height),
    };
    AVAssetWriterInputPixelBufferAdaptor* adaptor =
        [AVAssetWriterInputPixelBufferAdaptor assetWriterInputPixelBufferAdaptorWithAssetWriterInput:input sourcePixelBufferAttributes:attrs];
    if (![writer canAddInput:input]) return NULL;
    [writer addInput:input];
    if (![writer startWriting]) { NSLog(@"[GomiesClips] startWriting: %@", writer.error); return NULL; }
    [writer startSessionAtSourceTime:kCMTimeZero];

    GomiesMp4Writer* w = [GomiesMp4Writer new];
    w.writer = writer; w.input = input; w.adaptor = adaptor;
    w.width = width; w.height = height; w.fps = fps;
    return (__bridge_retained void*)w;
}

extern "C" int _GomiesMp4Append(void* handle, const unsigned char* bgra, int frameIndex)
{
    if (handle == NULL || bgra == NULL) return 0;
    GomiesMp4Writer* w = (__bridge GomiesMp4Writer*)handle;
    for (int i = 0; i < 1000 && !w.input.readyForMoreMediaData; i++) usleep(2000); // 2 s max
    if (!w.input.readyForMoreMediaData || w.writer.status != AVAssetWriterStatusWriting) return 0;

    CVPixelBufferRef pb = NULL;
    if (w.adaptor.pixelBufferPool) CVPixelBufferPoolCreatePixelBuffer(NULL, w.adaptor.pixelBufferPool, &pb);
    if (pb == NULL) CVPixelBufferCreate(NULL, w.width, w.height, kCVPixelFormatType_32BGRA, NULL, &pb);
    if (pb == NULL) return 0;

    CVPixelBufferLockBaseAddress(pb, 0);
    unsigned char* dst = (unsigned char*)CVPixelBufferGetBaseAddress(pb);
    size_t stride = CVPixelBufferGetBytesPerRow(pb);
    size_t row = (size_t)w.width * 4;
    for (int y = 0; y < w.height; y++) memcpy(dst + y * stride, bgra + y * row, row);
    CVPixelBufferUnlockBaseAddress(pb, 0);

    BOOL ok = [w.adaptor appendPixelBuffer:pb withPresentationTime:CMTimeMake(frameIndex, w.fps)];
    CVPixelBufferRelease(pb);
    return ok ? 1 : 0;
}

extern "C" int _GomiesMp4Finish(void* handle)
{
    if (handle == NULL) return 0;
    GomiesMp4Writer* w = (__bridge_transfer GomiesMp4Writer*)handle;
    [w.input markAsFinished];
    dispatch_semaphore_t done = dispatch_semaphore_create(0);
    [w.writer finishWritingWithCompletionHandler:^{ dispatch_semaphore_signal(done); }];
    dispatch_semaphore_wait(done, dispatch_time(DISPATCH_TIME_NOW, (int64_t)(10 * NSEC_PER_SEC)));
    if (w.writer.status != AVAssetWriterStatusCompleted) NSLog(@"[GomiesClips] finish: %@", w.writer.error);
    return w.writer.status == AVAssetWriterStatusCompleted ? 1 : 0;
}

extern "C" void _GomiesMp4Cancel(void* handle)
{
    if (handle == NULL) return;
    GomiesMp4Writer* w = (__bridge_transfer GomiesMp4Writer*)handle;
    [w.writer cancelWriting];
}
