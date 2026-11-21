#include <fbxsdk.h>
#include <vector>
#include <string>
#include <memory>
#include <cmath>
#include <algorithm>
#include <stdexcept>

struct Key { double time, value, incoming, outgoing; };
struct Bone { FbxNode* node; int parent; };
struct Context {
    FbxManager* manager = nullptr;
    FbxScene* scene = nullptr;
    std::vector<Bone> bones;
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
    FbxAnimStack* stack(int index) {
        if (index < 0 || index >= scene->GetSrcObjectCount<FbxAnimStack>())
            throw std::runtime_error("Invalid animation index.");
        return scene->GetSrcObject<FbxAnimStack>(index);
    }
    FbxAnimCurve* curve(int s, int b, int c) {
        auto st = stack(s);
        if (st->GetMemberCount<FbxAnimLayer>() != 1)
            throw std::runtime_error("Bake multiple animation layers in Blender before exporting.");
        if (b < 0 || b >= static_cast<int>(bones.size()) || c < 0 || c > 8)
            throw std::runtime_error("Invalid bone or channel.");
        auto node = bones[b].node;
        if (c >= 3 && c < 6) {
            EFbxRotationOrder order;
            node->GetRotationOrder(FbxNode::eSourcePivot, order);
            auto pre = node->GetPreRotation(FbxNode::eSourcePivot);
            auto post = node->GetPostRotation(FbxNode::eSourcePivot);
            if (order != eEulerXYZ || std::abs(pre[0])+std::abs(pre[1])+std::abs(pre[2])+
                std::abs(post[0])+std::abs(post[1])+std::abs(post[2]) > 1e-6)
                throw std::runtime_error("This armature uses rotation pivots or a non-XYZ rotation order. Bake to local XYZ Euler transforms first.");
        }
        const char* axes[] = { FBXSDK_CURVENODE_COMPONENT_X, FBXSDK_CURVENODE_COMPONENT_Y, FBXSDK_CURVENODE_COMPONENT_Z };
        auto layer = st->GetMember<FbxAnimLayer>(0);
        if (c < 3) return node->LclScaling.GetCurve(layer, axes[c], false);
        if (c < 6) return node->LclRotation.GetCurve(layer, axes[c-3], false);
        return node->LclTranslation.GetCurve(layer, axes[c-6], false);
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
        c->collect(c->scene->GetRootNode(), -1);
        if (c->bones.empty()) throw std::runtime_error("No skeleton bones found in this FBX.");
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
    try { auto curve = c->curve(s,b,channel); return curve ? curve->KeyGetCount() : 0; }
    catch (const std::exception& e) { c->error = e.what(); return -1; }
}
API int bc_read_keys(Context* c, int s, int b, int channel, Key* keys, int capacity) {
    try {
        auto curve = c->curve(s,b,channel);
        if (!curve || capacity < curve->KeyGetCount()) throw std::runtime_error("Invalid curve buffer.");
        int n = curve->KeyGetCount();
        for (int i = 0; i < n; ++i) {
            keys[i] = {curve->KeyGetTime(i).GetSecondDouble()*c->fps, curve->KeyGetValue(i),
                curve->KeyGetLeftDerivative(i)/c->fps, curve->KeyGetRightDerivative(i)/c->fps};
        }
        for (int i = 0; i+1 < n; ++i) {
            auto a = keys[i]; auto z = keys[i+1];
            double h = z.time-a.time, d = z.value-a.value, m0 = a.outgoing*h, m1 = z.incoming*h;
            for (double u : {0.125,0.25,0.5,0.75,0.875}) {
                FbxTime t; t.SetSecondDouble((a.time+u*h)/c->fps);
                double expected = curve->Evaluate(t);
                double actual = ((-2*d+m0+m1)*u+3*d-2*m0-m1)*u*u+m0*u+a.value;
                if (std::abs(expected-actual) > std::max(1e-5,std::abs(expected)*2e-6))
                    throw std::runtime_error("Weighted or stepped source curve: bake this animation in Blender first.");
            }
        }
        return n;
    } catch (const std::exception& e) { c->error = e.what(); return -1; }
}
