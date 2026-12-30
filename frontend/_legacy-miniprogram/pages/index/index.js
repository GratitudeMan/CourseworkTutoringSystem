const app = getApp();

Page({
  data: {
    apiBase: "http://localhost:5000/api/v1"
  },

  goUpload() {
    wx.navigateTo({ url: "/pages/homework/upload" });
  }
});
