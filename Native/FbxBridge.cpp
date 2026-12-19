#include <fbxsdk.h>
#include <vector>
#include <string>
#include <memory>
#include <cmath>
#include <algorithm>
#include <stdexcept>

struct Key { double time, value, incoming, outgoing; };
struct Bone { FbxNode* node; int parent; };
static const char* axes[] = { FBXSDK_CURVENODE_COMPONENT_X, FBXSDK_CURVENODE_COMPONENT_Y, FBXSDK_CURVENODE_COMPONENT_Z };
struct Track {
    FbxAnimCurve* curve;
    Key fixed;
    bool useFixed;
    int count() const { return useFixed ? 1 : curve ? curve->KeyGetCount() : 0; }
};

// FBX weighted handles change the time parameter. A single Hermite cubic
// using just the endpoint slopes need not follow the SDK's evaluated curve.
struct CurveReader {
    FbxAnimCurve* curve;
    double fps;
    std::vector<Key>& keys;

    double sample(double frame) const {
        FbxTime t; t.SetSecondDouble(frame/fps);
        return curve->Evaluate(t);
    }
    void append(Key key) {
        if (keys.size() >= 65535) throw std::runtime_error("Too many keys for a BFSKA curve.");
        keys.push_back(key);
    }
    void segment(Key end, int depth = 0) {
        auto start = keys.back();
        double h = end.time-start.time, d = end.value-start.value;
        if (!(h > 0)) throw std::runtime_error("Invalid FBX key times.");
        double m0 = start.outgoing*h, m1 = end.incoming*h;
        for (int attempt = 0; attempt < 2; ++attempt) {
            if (attempt) {
                // Solve for endpoint slopes from two interior SDK samples.
                double p = 27*(sample(start.time+h/3)-start.value)-7*d;
                double q = 27*(sample(start.time+2*h/3)-start.value)-20*d;
                m0 = (2*p-q)/6;
                m1 = (p-2*q)/6;
            }
            bool fits = true;
            for (double u : {0.0625,0.125,0.25,0.5,0.75,0.875,0.9375}) {
                double expected = sample(start.time+u*h);
                double actual = ((-2*d+m0+m1)*u+3*d-2*m0-m1)*u*u+m0*u+start.value;
                if (!std::isfinite(actual) || !std::isfinite(expected) ||
                    std::abs(expected-actual) > std::max(1e-6,std::abs(expected)*4e-7)) {
                    fits = false; break;
                }
            }
            if (fits) {
                keys.back().outgoing = m0/h;
                end.incoming = m1/h;
                append(end);
                return;
            }
        }
        if (depth >= 16) throw std::runtime_error("Cannot fit the FBX curve within sampling precision.");
        double mid = start.time + h/2;
        segment({mid,sample(mid),0,0},depth+1);
        segment(end,depth+1);
    }
    void step(Key end, bool next) {
        // BFSKA transform curves are continuous. Confine the jump to a
        // subframe interval adjacent to the boundary, including reverse holds.
        auto& start = keys.back();
        start.outgoing = end.incoming = 0;
        if (start.value != end.value) {
            double boundary = next ? start.time : end.time;
            double gap = std::min((end.time-start.time)/2,
                std::max(1.0/4096, std::abs(boundary)*2.4e-7));
            append({next ? boundary+gap : boundary-gap, next ? end.value : start.value, 0, 0});
        }
        append(end);
    }
};
struct Context {
    FbxManager* manager = nullptr;
    FbxScene* scene = nullptr;
    std::vector<Bone> bones;
    std::vector<Key> prepared;
    int preparedStack = -1, preparedBone = -1, preparedChannel = -1;
    bool nullRig = false;
    double fps = 30;
    std::string error;
    ~Context() { if (manager) manager->Destroy(); }
    void collect(FbxNode* node, int parent) {
        auto attr = node->GetNodeAttribute();
        if (attr && attr->GetAttributeType() == FbxNodeAttribute::eSkeleton) {
            bones.push_back({node, parent});
            parent = static_cast<int>(bones.size()) - 1;
        }
        for (int i = 0; i < node->GetChildCount(); ++i) collect(node->GetChild(i), parent);
    }
    bool hasKeys(FbxNode* node) {
        for (int s = 0; s < scene->GetSrcObjectCount<FbxAnimStack>(); ++s) {
            auto st = stack(s);
            for (int i = 0; i < st->GetMemberCount<FbxAnimLayer>(); ++i) {
                auto layer = st->GetMember<FbxAnimLayer>(i);
                for (auto prop : {node->LclTranslation, node->LclRotation, node->LclScaling})
                    for (auto axis : axes) {
                        auto c = prop.GetCurve(layer, axis, false);
                        if (c && c->KeyGetCount()) return true;
                    }
            }
        }
        return false;
    }
    // Animation-only Max exports can represent the whole rig as nulls.
    // Retain unkeyed parents, but prune unrelated helper branches.
    void collectNulls(FbxNode* node, int parent) {
        auto attr = node->GetNodeAttribute();
        if (attr && attr->GetAttributeType() != FbxNodeAttribute::eNull) return;
        int index = static_cast<int>(bones.size());
        bones.push_back({node, parent});
        for (int i = 0; i < node->GetChildCount(); ++i) collectNulls(node->GetChild(i), index);
        if (bones.size() == index + 1 && !hasKeys(node)) bones.pop_back();
    }
    FbxAnimStack* stack(int index) {
        if (index < 0 || index >= scene->GetSrcObjectCount<FbxAnimStack>())
            throw std::runtime_error("Invalid animation index.");
        return scene->GetSrcObject<FbxAnimStack>(index);
    }
    // A single key has the same value throughout the take. Max can put
    // these setup keys at -1, which must not delay the whole animation.
    double constantFrame(int s, FbxTime time) {
        auto span = stack(s)->GetLocalTimeSpan();
        if (span.GetStop() > span.GetStart()) {
            if (time < span.GetStart()) time = span.GetStart();
            if (time > span.GetStop()) time = span.GetStop();
        }
        return time.GetSecondDouble()*fps;
    }
    Track track(int s, int b, int c) {
        auto st = stack(s);
        if (st->GetMemberCount<FbxAnimLayer>() != 1)
            throw std::runtime_error("Bake the animation into a single layer before exporting.");
        if (b < 0 || b >= static_cast<int>(bones.size()) || c < 0 || c > 8)
            throw std::runtime_error("Invalid bone or channel.");
        auto node = bones[b].node;
        auto layer = st->GetMember<FbxAnimLayer>(0);
        if (c < 3) return {node->LclScaling.GetCurve(layer, axes[c], false)};
        if (c >= 6) return {node->LclTranslation.GetCurve(layer, axes[c-6], false)};
        if (c >= 3 && c < 6) {
            EFbxRotationOrder order;
            node->GetRotationOrder(FbxNode::eSourcePivot, order);
            auto pre = node->GetPreRotation(FbxNode::eSourcePivot);
            auto post = node->GetPostRotation(FbxNode::eSourcePivot);
            if (order != eEulerXYZ || std::abs(pre[0])+std::abs(pre[1])+std::abs(pre[2])+
                std::abs(post[0])+std::abs(post[1])+std::abs(post[2]) > 1e-6) {
                // Evaluate static pre/post rotations in the active take. Never
                // decompose animated Euler curves: doing so can drop full turns.
                FbxAnimCurve* keyed = nullptr;
                for (auto axis : axes) {
                    auto curve = node->LclRotation.GetCurve(layer, axis, false);
                    if (!curve || !curve->KeyGetCount()) continue;
                    if (curve->KeyGetCount() > 1)
                        throw std::runtime_error("Bake animated rotation pivots or non-XYZ rotations to local XYZ Euler transforms first.");
                    keyed = curve;
                }
                if (!keyed) return {};
                if (scene->GetCurrentAnimationStack() != st) scene->SetCurrentAnimationStack(st);
                auto time = keyed->KeyGetTime(0);
                auto xyz = node->EvaluateLocalTransform(time).GetR();
                return {nullptr, {constantFrame(s,time), xyz[c-3], 0, 0}, true};
            }
        }
        return {node->LclRotation.GetCurve(layer, axes[c-3], false)};
    }
    void prepare(int s, int b, int channel) {
        prepared.clear();
        preparedStack = -1;
        auto source = track(s,b,channel);
        if (!source.count()) return;
        if (source.useFixed) prepared.push_back(source.fixed);
        else {
            auto curve = source.curve;
            int first = 0, last = source.count()-1;
            // Max also writes setup keys on animated helpers. Discard the
            // preroll only when a key exists at the take boundary itself.
            if (nullRig) {
                auto span = stack(s)->GetLocalTimeSpan();
                int i = 0;
                while (i < last && curve->KeyGetTime(i) < span.GetStart()) ++i;
                if (span.GetStop() > span.GetStart() && curve->KeyGetTime(i) == span.GetStart()) first = i;
            }
            CurveReader reader{curve,fps,prepared};
            if (first == last) {
                reader.append({constantFrame(s,curve->KeyGetTime(first)),curve->KeyGetValue(first),0,0});
            } else for (int i = first; i <= last; ++i) {
                Key key{curve->KeyGetTime(i).GetSecondDouble()*fps,curve->KeyGetValue(i),
                    curve->KeyGetLeftDerivative(i)/fps,curve->KeyGetRightDerivative(i)/fps};
                if (i == first) reader.append(key);
                else if (curve->KeyGetInterpolation(i-1) == FbxAnimCurveDef::eInterpolationConstant)
                    reader.step(key,curve->KeyGetConstantMode(i-1) == FbxAnimCurveDef::eConstantNext);
                else if (curve->KeyGetInterpolation(i-1) == FbxAnimCurveDef::eInterpolationLinear) {
                    // Re-sampling a straight segment near zero can amplify SDK float noise.
                    auto& start = prepared.back();
                    if (!(key.time > start.time)) throw std::runtime_error("Invalid FBX key times.");
                    start.outgoing = key.incoming = (key.value-start.value)/(key.time-start.time);
                    reader.append(key);
                }
                else reader.segment(key);
            }
        }
        preparedStack = s; preparedBone = b; preparedChannel = channel;
    }
};
static thread_local std::string openError;
#define API extern "C" __declspec(dllexport)
API const char* bc_open_error() { return openError.c_str(); }
API Context* bc_open(const char* path) {
    try {
        auto c = std::make_unique<Context>();
        c->manager = FbxManager::Create();
        if (!c->manager) throw std::runtime_error("Cannot create FBX manager.");
        c->manager->SetIOSettings(FbxIOSettings::Create(c->manager, IOSROOT));
        c->scene = FbxScene::Create(c->manager, "BFSKA Creator");
        auto importer = FbxImporter::Create(c->manager, "");
        if (!importer->Initialize(path, -1, c->manager->GetIOSettings()) || !importer->Import(c->scene))
            throw std::runtime_error(importer->GetStatus().GetErrorString());
        importer->Destroy();
        auto& settings = c->scene->GetGlobalSettings();
        c->fps = settings.GetTimeMode() == FbxTime::eCustom ? settings.GetCustomFrameRate() : FbxTime::GetFrameRate(settings.GetTimeMode());
        if (!std::isfinite(c->fps) || c->fps <= 0) throw std::runtime_error("The FBX has no valid frame rate.");
        auto root = c->scene->GetRootNode();
        c->collect(root, -1);
        c->nullRig = c->bones.empty();
        if (c->nullRig)
            for (int i = 0; i < root->GetChildCount(); ++i) c->collectNulls(root->GetChild(i), -1);
        if (c->bones.empty()) throw std::runtime_error("No skeleton bones or animated nulls found in this FBX.");
        return c.release();
    } catch (const std::exception& e) { openError = e.what(); return nullptr; }
}
API void bc_close(Context* c) { delete c; }
API double bc_fps(Context* c) { return c->fps; }
API int bc_bone_count(Context* c) { return static_cast<int>(c->bones.size()); }
API const char* bc_bone_name(Context* c, int b) { return c->bones.at(b).node->GetName(); }
API int bc_bone_parent(Context* c, int b) { return c->bones.at(b).parent; }
API double bc_base_value(Context* c, int b, int channel) {
    auto node = c->bones.at(b).node;
    auto value = channel < 3 ? node->LclScaling.Get() : channel < 6 ? node->LclRotation.Get() : node->LclTranslation.Get();
    return value[channel % 3];
}
API int bc_stack_count(Context* c) { return c->scene->GetSrcObjectCount<FbxAnimStack>(); }
API const char* bc_stack_name(Context* c, int s) { return c->stack(s)->GetName(); }
API double bc_stack_frames(Context* c, int s) { return c->stack(s)->GetLocalTimeSpan().GetDuration().GetSecondDouble() * c->fps; }
API const char* bc_error(Context* c) { return c->error.c_str(); }
API int bc_key_count(Context* c, int s, int b, int channel) {
    try {
        c->prepare(s,b,channel);
        return static_cast<int>(c->prepared.size());
    }
    catch (const std::exception& e) { c->error = e.what(); return -1; }
}
API int bc_read_keys(Context* c, int s, int b, int channel, Key* keys, int capacity) {
    try {
        if (s != c->preparedStack || b != c->preparedBone || channel != c->preparedChannel)
            c->prepare(s,b,channel);
        int n = static_cast<int>(c->prepared.size());
        if (!n || !keys || capacity < n) throw std::runtime_error("Invalid curve buffer.");
        std::copy(c->prepared.begin(),c->prepared.end(),keys);
        return n;
    } catch (const std::exception& e) { c->error = e.what(); return -1; }
}
